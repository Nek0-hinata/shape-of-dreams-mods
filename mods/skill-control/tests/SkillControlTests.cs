using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using HarmonyLib;
using UnityEngine;

namespace ShapeOfDreamsSkillControl.Tests
{
    internal static class SkillControlTests
    {
        private static string _managedDir = string.Empty;
        private static string _testDir = string.Empty;
        private static int _onlySuite = 0;

        private static int Main(string[] args)
        {
            _testDir = AppDomain.CurrentDomain.BaseDirectory;
            if (args != null && args.Length > 0 && !string.IsNullOrEmpty(args[0]))
            {
                _managedDir = args[0];
            }
            if (args != null && args.Length > 1)
            {
                int parsed;
                if (int.TryParse(args[1], out parsed)) _onlySuite = parsed;
            }

            AppDomain.CurrentDomain.AssemblyResolve += ResolveGameAssembly;
            return RunAll();
        }

        private static Assembly ResolveGameAssembly(object sender, ResolveEventArgs args)
        {
            string simple = new AssemblyName(args.Name).Name;
            // Never override Mono's own BCL assemblies with the game's copies.
            if (simple == "mscorlib"
                || simple == "System"
                || simple == "System.Core"
                || simple == "netstandard"
                || simple == "System.IO.Compression"
                || simple == "System.Runtime.Serialization")
            {
                return null;
            }

            string file = simple + ".dll";
            if (!string.IsNullOrEmpty(_testDir))
            {
                string local = Path.Combine(_testDir, file);
                if (File.Exists(local)) return Assembly.LoadFrom(local);
            }
            if (!string.IsNullOrEmpty(_managedDir))
            {
                string managed = Path.Combine(_managedDir, file);
                if (File.Exists(managed)) return Assembly.LoadFrom(managed);
            }
            return null;
        }

        private sealed class SuiteEntry
        {
            public string Name;
            public Action Body;

            public SuiteEntry(string name, Action body)
            {
                Name = name;
                Body = body;
            }
        }

        private static int _suitesPassed;
        private static int _suitesFailed;
        private static int _testsPassed;
        private static readonly List<string> _failures = new List<string>();
        private static string _currentSuite = string.Empty;
        private static int _currentSuiteFailures;

        private static FieldInfo _unityCachedPtrField;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int RunAll()
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;
            _unityCachedPtrField = typeof(UnityEngine.Object).GetField("m_CachedPtr", BindingFlags.Instance | BindingFlags.NonPublic);

            SuiteEntry[] suites = new[]
            {
                new SuiteEntry("Suite 1: Harmony Patch Targets", RunSuite1_HarmonyPatchTargets),
                new SuiteEntry("Suite 2: DamageProcessorGroupPatch Transpiler", RunSuite2_DamageProcessorTranspiler),
                new SuiteEntry("Suite 3: AttributionMath", RunSuite3_AttributionMath),
                new SuiteEntry("Suite 4: CombatClock", RunSuite4_CombatClock),
                new SuiteEntry("Suite 5: ExpressionMath", RunSuite5_ExpressionMath),
                new SuiteEntry("Suite 6: GemRegistry 105/105 Bijection & Contracts", RunSuite6_GemRegistry),
                new SuiteEntry("Suite 7: NativeStatProjector", RunSuite7_NativeStatProjector),
                new SuiteEntry("Suite 8: LoadoutEpochTracker & EmpiricalImpactSolver", RunSuite8_EpochAndEmpiricalSolver),
                new SuiteEntry("Suite 9: ColdStartSolver & GemCatalogAnalyzer", RunSuite9_ColdStartSolver),
                new SuiteEntry("Suite 10: CombatSyncProtocol v8 & Chunk Reassembler", RunSuite10_CombatSyncProtocol),
                new SuiteEntry("Suite 11: AutoCastController & ModConfig v9", RunSuite11_AutoCastAndConfig),
                new SuiteEntry("Suite 12: Loc, TooltipRenderer & ScopeSnapshot Immutability", RunSuite12_LocTooltipSnapshot),
                new SuiteEntry("Suite 13: Live-QA Regressions (Monster Taken, Incoming Mit, Non-CJK)", RunSuite13_LiveQaRegressions),
                new SuiteEntry("Suite 14: Option A Theoretical Optimum (S1-S7 & A1-A3)", RunSuite14_OptionATheoreticalOptimum),
                new SuiteEntry("Suite 15: Release-Grade Audit Regressions", RunSuite15_ReleaseGradeAuditRegressions),
                new SuiteEntry("Suite 16: Progressive Experience Tiers & 3-Level Tooltips", RunSuite16_ProgressiveExperienceTiers),
            };

            int totalSuitesRun = 0;
            for (int i = 0; i < suites.Length; i++)
            {
                if (_onlySuite > 0 && (i + 1) != _onlySuite) continue;
                totalSuitesRun++;
                _currentSuite = suites[i].Name;
                _currentSuiteFailures = 0;
                Console.WriteLine("=== " + _currentSuite + " ===");
                try
                {
                    suites[i].Body();
                }
                catch (Exception ex)
                {
                    _currentSuiteFailures++;
                    _failures.Add(_currentSuite + " (unhandled) -> " + ex.GetType().Name + ": " + ex.Message);
                }

                if (_currentSuiteFailures == 0)
                {
                    _suitesPassed++;
                    Console.WriteLine("SUITE PASS: " + _currentSuite);
                }
                else
                {
                    _suitesFailed++;
                    Console.WriteLine("SUITE FAIL: " + _currentSuite + " (" + _currentSuiteFailures + " failure(s))");
                }
            }

            Console.WriteLine("");
            Console.WriteLine(string.Format(
                "Summary: Suites={0}/{1} passed, Tests={2} passed, {3} failed.",
                _suitesPassed,
                totalSuitesRun,
                _testsPassed,
                _failures.Count));

            if (_failures.Count > 0)
            {
                for (int i = 0; i < _failures.Count; i++)
                {
                    Console.WriteLine("FAIL: " + _failures[i]);
                }
                return 1;
            }
            return 0;
        }

        private static void Test(string name, Action body)
        {
            try
            {
                body();
                _testsPassed++;
                Console.WriteLine("  PASS: " + name);
            }
            catch (Exception ex)
            {
                _currentSuiteFailures++;
                _failures.Add("[" + _currentSuite + "] " + name + " -> " + ex.Message);
                Console.WriteLine("  FAIL: " + name + " -> " + ex.Message);
            }
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void AssertFalse(bool condition, string message)
        {
            if (condition) throw new Exception(message);
        }

        private static void AssertNotNull(object obj, string message)
        {
            if (obj == null) throw new Exception(message);
        }

        private static void AssertNull(object obj, string message)
        {
            if (obj != null) throw new Exception(message + " (got: " + obj + ")");
        }

        private static void AssertEqual(object expected, object actual, string message)
        {
            if (!object.Equals(expected, actual))
            {
                throw new Exception(string.Format(
                    "{0} (expected: {1}, actual: {2})",
                    message,
                    expected == null ? "<null>" : expected.ToString(),
                    actual == null ? "<null>" : actual.ToString()));
            }
        }

        private static void AssertNear(double expected, double actual, double tolerance, string message)
        {
            if (double.IsNaN(actual) || double.IsInfinity(actual) || Math.Abs(expected - actual) > tolerance)
            {
                throw new Exception(string.Format(
                    "{0} (expected: {1:G9}, actual: {2:G9}, tol: {3:G6})",
                    message,
                    expected,
                    actual,
                    tolerance));
            }
        }

        private static void AssertThrows<TException>(Action action, string message) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }
            catch (Exception ex)
            {
                throw new Exception(message + " (expected " + typeof(TException).Name + ", got " + ex.GetType().Name + ": " + ex.Message + ")");
            }
            throw new Exception(message + " (no exception thrown)");
        }

        private static T CreateAliveUnityMock<T>() where T : UnityEngine.Object
        {
            object raw = FormatterServices.GetUninitializedObject(typeof(T));
            AssertNotNull(_unityCachedPtrField, "UnityEngine.Object.m_CachedPtr field must exist.");
            _unityCachedPtrField.SetValue(raw, new IntPtr(1));
            T typed = (T)raw;
            AssertTrue(typed != null, "Mock UnityEngine.Object should evaluate as alive (!= null).");
            return typed;
        }

        private static void SetField(object target, string fieldName, object value)
        {
            FieldInfo f = FindFieldRecursive(target.GetType(), fieldName);
            AssertNotNull(f, "Field " + target.GetType().Name + "." + fieldName + " not found.");
            f.SetValue(target, value);
        }

        private static FieldInfo FindFieldRecursive(Type type, string fieldName)
        {
            Type cur = type;
            while (cur != null && cur != typeof(object))
            {
                FieldInfo f = cur.GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (f != null) return f;
                cur = cur.BaseType;
            }
            return null;
        }

        private static PropertyInfo FindPropertyRecursive(Type type, string propName)
        {
            Type cur = type;
            while (cur != null && cur != typeof(object))
            {
                PropertyInfo p = cur.GetProperty(propName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (p != null) return p;
                cur = cur.BaseType;
            }
            return null;
        }

        private static ScalingValue MakeScaling(float baseVal, float apFactor, float adFactor, LevelScaling leveling)
        {
            ScalingValue sv = new ScalingValue();
            sv.baseValue = baseVal;
            sv.apFactor = apFactor;
            sv.adFactor = adFactor;
            sv.leveling = leveling;
            return sv;
        }

        private static string CreateTempDir(string tag)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sod_sc_test_" + tag + "_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void SafeDeleteDir(string dir)
        {
            try
            {
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
            catch
            {
            }
        }

        // =========================================================================
        // Suite 1: Harmony Patch Targets Resolution
        // =========================================================================

        private static void RunSuite1_HarmonyPatchTargets()
        {
            Test("GetAllPatchTypes_ContainsRequiredV2Patches", delegate
            {
                Type[] patchTypes = ShapeOfDreamsSkillControl.GetAllPatchTypes();
                AssertNotNull(patchTypes, "GetAllPatchTypes returned null.");
                AssertTrue(patchTypes.Length >= 40, "Expected at least 40 patch types, got " + patchTypes.Length);

                HashSet<Type> set = new HashSet<Type>(patchTypes);
                AssertEqual(patchTypes.Length, set.Count, "GetAllPatchTypes must not contain duplicates.");

                Type[] required = new[]
                {
                    typeof(DamageOriginPatch),
                    typeof(ApplyElementalPatch),
                    typeof(HeroKnockedOutPatch),
                    typeof(HeroDeathPatch),
                    typeof(DamageProcessorGroupPatch),
                    typeof(CharcoalProjectileScalingPatch),
                    typeof(GemGetValueScalingPatch),
                    typeof(AbilityCastCompletePatch),
                    typeof(BismuthAutoCastPatch),
                    typeof(ParanoiaAutoCastPatch),
                    typeof(AutoCastQueuePatch),
                    typeof(MassCleanseInstancePatch),
                    typeof(EditSkillShrineTooltipPatch),
                    typeof(SkillDescriptionTooltipPatch),
                    typeof(GemDescriptionTooltipPatch),
                    typeof(ChaosItemTooltipPatch),
                    typeof(CorruptedChaosItemTooltipPatch),
                    typeof(InteractGemTooltipPatch),
                    typeof(DamageDataSetActorPatch),
                    typeof(NativeShieldEventScopePatch),
                    typeof(ShieldEffectSetAmountPatch),
                    typeof(HeroSkillSwapGuardPatch),
                    typeof(HeroSkillClientLoadoutPatch),
                    typeof(ElementalResetDecayTimerPatch),
                };
                for (int i = 0; i < required.Length; i++)
                {
                    AssertTrue(set.Contains(required[i]), "Missing required patch type: " + required[i].Name);
                }
            });

            Test("AllPatchTypes_ResolveNonNullAgainstGameAssemblies", delegate
            {
                Type[] patchTypes = ShapeOfDreamsSkillControl.GetAllPatchTypes();
                int totalResolvedMethods = 0;

                for (int i = 0; i < patchTypes.Length; i++)
                {
                    Type pt = patchTypes[i];
                    List<MethodBase> targets = ResolveHarmonyTargets(pt);
                    AssertTrue(targets.Count > 0, "Patch " + pt.Name + " resolved 0 target methods.");
                    for (int j = 0; j < targets.Count; j++)
                    {
                        AssertNotNull(targets[j], "Patch " + pt.Name + " yielded null target at index " + j);
                    }

                    bool hasHandler =
                        pt.GetMethod("Prefix", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) != null
                        || pt.GetMethod("Postfix", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) != null
                        || pt.GetMethod("Transpiler", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) != null
                        || pt.GetMethod("Finalizer", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) != null;
                    AssertTrue(hasHandler, "Patch " + pt.Name + " defines no Prefix/Postfix/Transpiler/Finalizer.");

                    totalResolvedMethods += targets.Count;
                }

                // Multi-target patches must resolve every expected overload/member.
                AssertEqual(2, ResolveHarmonyTargets(typeof(DamageOriginPatch)).Count, "DamageOriginPatch must resolve both FinalDamageData & FinalHealData overloads.");
                AssertEqual(2, ResolveHarmonyTargets(typeof(DamageProcessorGroupPatch)).Count, "DamageProcessorGroupPatch must resolve Process & ProcessMerged.");
                AssertEqual(6, ResolveHarmonyTargets(typeof(LoadoutChangePatch)).Count, "LoadoutChangePatch must resolve all 6 loadout methods.");
                AssertEqual(2, ResolveHarmonyTargets(typeof(NativeShieldEventScopePatch)).Count, "NativeShieldEventScopePatch must resolve DoShield & AddAmount.");
                AssertEqual(2, ResolveHarmonyTargets(typeof(HeroSkillSwapGuardPatch)).Count, "HeroSkillSwapGuardPatch must resolve gem & skill swap commands.");
                AssertEqual(6, ResolveHarmonyTargets(typeof(HeroSkillClientLoadoutPatch)).Count, "HeroSkillClientLoadoutPatch must resolve all 6 client loadout RPCs.");
                AssertTrue(totalResolvedMethods >= 54, "Expected >= 54 total resolved patch targets, got " + totalResolvedMethods);
            });
        }

        private static List<MethodBase> ResolveHarmonyTargets(Type patchType)
        {
            List<MethodBase> results = new List<MethodBase>();
            BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

            MethodInfo targetMethods = patchType.GetMethod("TargetMethods", flags);
            if (targetMethods != null)
            {
                IEnumerable enumerable = targetMethods.Invoke(null, null) as IEnumerable;
                AssertNotNull(enumerable, patchType.Name + ".TargetMethods returned null.");
                foreach (object item in enumerable)
                {
                    MethodBase mb = item as MethodBase;
                    AssertNotNull(mb, patchType.Name + ".TargetMethods yielded a null MethodBase.");
                    results.Add(mb);
                }
                return results;
            }

            MethodInfo targetMethod = patchType.GetMethod("TargetMethod", flags);
            if (targetMethod != null)
            {
                MethodBase mb = targetMethod.Invoke(null, null) as MethodBase;
                AssertNotNull(mb, patchType.Name + ".TargetMethod returned null.");
                results.Add(mb);
                return results;
            }

            List<HarmonyMethod> attrMethods = HarmonyMethodExtensions.GetFromType(patchType);
            AssertTrue(attrMethods != null && attrMethods.Count > 0, patchType.Name + " has no [HarmonyPatch] attributes.");
            HarmonyMethod merged = HarmonyMethod.Merge(attrMethods);
            AssertNotNull(merged.declaringType, patchType.Name + " [HarmonyPatch] has null declaringType.");

            MethodBase resolved = null;
            MethodType mt = merged.methodType.HasValue ? merged.methodType.Value : MethodType.Normal;
            if (mt == MethodType.Constructor)
            {
                resolved = AccessTools.Constructor(merged.declaringType, merged.argumentTypes);
            }
            else if (mt == MethodType.StaticConstructor)
            {
                resolved = AccessTools.Constructor(merged.declaringType, merged.argumentTypes, true);
            }
            else if (mt == MethodType.Getter)
            {
                resolved = AccessTools.PropertyGetter(merged.declaringType, merged.methodName);
            }
            else if (mt == MethodType.Setter)
            {
                resolved = AccessTools.PropertySetter(merged.declaringType, merged.methodName);
            }
            else
            {
                resolved = AccessTools.Method(merged.declaringType, merged.methodName, merged.argumentTypes);
            }

            AssertNotNull(
                resolved,
                string.Format("Failed to resolve [HarmonyPatch] on {0} ({1}.{2})", patchType.Name, merged.declaringType.FullName, merged.methodName));
            results.Add(resolved);
            return results;
        }

        // =========================================================================
        // Suite 2: DamageProcessorGroupPatch.Transpiler
        // =========================================================================

        private static void RunSuite2_DamageProcessorTranspiler()
        {
            MethodInfo trackedMethod = AccessTools.Method(typeof(TelemetryRuntime), "InvokeTracked");
            AssertNotNull(trackedMethod, "TelemetryRuntime.InvokeTracked must exist.");

            string[] methodNames = { "Process", "ProcessMerged" };
            for (int i = 0; i < methodNames.Length; i++)
            {
                string methodName = methodNames[i];
                Test("Transpiler_ReplacesDataProcessorInvoke_In_" + methodName, delegate
                {
                    Type groupType = typeof(DataProcessorGroup<DamageData, Actor, Entity>);
                    MethodInfo original = AccessTools.Method(groupType, methodName);
                    AssertNotNull(original, "Missing DataProcessorGroup<DamageData, Actor, Entity>." + methodName);

                    List<CodeInstruction> before = ReadMethodInstructions(original);
                    AssertTrue(before != null && before.Count > 0, "Could not read IL instructions for " + methodName);

                    int originalInvokes = CountDataProcessorInvokes(before);
                    AssertTrue(originalInvokes > 0, methodName + " should contain at least 1 DataProcessor.Invoke callvirt.");

                    List<CodeInstruction> after = new List<CodeInstruction>(
                        DamageProcessorGroupPatch.Transpiler(before, original));

                    int remainingInvokes = CountDataProcessorInvokes(after);
                    int trackedCalls = 0;
                    for (int k = 0; k < after.Count; k++)
                    {
                        if (after[k].opcode == OpCodes.Call && object.Equals(after[k].operand, trackedMethod))
                        {
                            trackedCalls++;
                        }
                    }

                    AssertEqual(0, remainingInvokes, methodName + " still contains unreplaced DataProcessor.Invoke calls.");
                    AssertEqual(originalInvokes, trackedCalls, methodName + " InvokeTracked call count should match original Invoke count.");
                });
            }

            Test("Transpiler_ThrowsWhenNoProcessorInvokePresent", delegate
            {
                List<CodeInstruction> dummy = new List<CodeInstruction>();
                dummy.Add(new CodeInstruction(OpCodes.Nop));
                dummy.Add(new CodeInstruction(OpCodes.Ret));
                AssertThrows<InvalidOperationException>(delegate
                {
                    List<CodeInstruction> unused = new List<CodeInstruction>(
                        DamageProcessorGroupPatch.Transpiler(dummy, null));
                }, "Transpiler must abort with InvalidOperationException when no DataProcessor.Invoke is found.");
            });
        }

        private static int CountDataProcessorInvokes(IList<CodeInstruction> il)
        {
            int count = 0;
            for (int i = 0; i < il.Count; i++)
            {
                MethodInfo called = il[i].operand as MethodInfo;
                if (il[i].opcode == OpCodes.Callvirt
                    && called != null
                    && called.Name == "Invoke"
                    && called.DeclaringType != null
                    && called.DeclaringType.IsGenericType
                    && called.DeclaringType.GetGenericTypeDefinition() == typeof(DataProcessor<,,>))
                {
                    count++;
                }
            }
            return count;
        }

        private static OpCode[] _singleByteOpCodes;
        private static OpCode[] _multiByteOpCodes;

        private static void EnsureOpCodeTables()
        {
            if (_singleByteOpCodes != null) return;
            _singleByteOpCodes = new OpCode[256];
            _multiByteOpCodes = new OpCode[256];
            FieldInfo[] fields = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static);
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i].FieldType != typeof(OpCode)) continue;
                OpCode op = (OpCode)fields[i].GetValue(null);
                ushort val = (ushort)op.Value;
                if (val < 256)
                {
                    _singleByteOpCodes[val] = op;
                }
                else if ((val & 0xFF00) == 0xFE00)
                {
                    _multiByteOpCodes[val & 0xFF] = op;
                }
            }
        }

        private static List<CodeInstruction> ReadMethodInstructions(MethodBase method)
        {
            EnsureOpCodeTables();
            MethodBody body = method.GetMethodBody();
            AssertNotNull(body, "MethodBody null for " + method.Name);
            byte[] il = body.GetILAsByteArray();
            AssertTrue(il != null && il.Length > 0, "Empty IL for " + method.Name);

            Module module = method.Module;
            Type[] typeArgs = method.DeclaringType != null && method.DeclaringType.IsGenericType
                ? method.DeclaringType.GetGenericArguments()
                : Type.EmptyTypes;
            Type[] methodArgs = method.IsGenericMethod
                ? method.GetGenericArguments()
                : Type.EmptyTypes;

            List<CodeInstruction> result = new List<CodeInstruction>();
            int pos = 0;
            while (pos < il.Length)
            {
                OpCode op;
                byte b = il[pos++];
                if (b == 0xFE)
                {
                    op = _multiByteOpCodes[il[pos++]];
                }
                else
                {
                    op = _singleByteOpCodes[b];
                }

                object operand = null;
                switch (op.OperandType)
                {
                    case OperandType.InlineNone:
                        break;
                    case OperandType.ShortInlineBrTarget:
                    case OperandType.ShortInlineI:
                    case OperandType.ShortInlineVar:
                        operand = il[pos++];
                        break;
                    case OperandType.InlineVar:
                        operand = BitConverter.ToInt16(il, pos);
                        pos += 2;
                        break;
                    case OperandType.InlineI:
                    case OperandType.InlineBrTarget:
                    case OperandType.ShortInlineR:
                    case OperandType.InlineSig:
                        operand = BitConverter.ToInt32(il, pos);
                        pos += 4;
                        break;
                    case OperandType.InlineI8:
                    case OperandType.InlineR:
                        operand = BitConverter.ToInt64(il, pos);
                        pos += 8;
                        break;
                    case OperandType.InlineString:
                        {
                            int token = BitConverter.ToInt32(il, pos);
                            pos += 4;
                            operand = module.ResolveString(token);
                            break;
                        }
                    case OperandType.InlineField:
                        {
                            int token = BitConverter.ToInt32(il, pos);
                            pos += 4;
                            operand = module.ResolveField(token, typeArgs, methodArgs);
                            break;
                        }
                    case OperandType.InlineType:
                        {
                            int token = BitConverter.ToInt32(il, pos);
                            pos += 4;
                            operand = module.ResolveType(token, typeArgs, methodArgs);
                            break;
                        }
                    case OperandType.InlineMethod:
                        {
                            int token = BitConverter.ToInt32(il, pos);
                            pos += 4;
                            operand = module.ResolveMethod(token, typeArgs, methodArgs);
                            break;
                        }
                    case OperandType.InlineTok:
                        {
                            int token = BitConverter.ToInt32(il, pos);
                            pos += 4;
                            operand = module.ResolveMember(token, typeArgs, methodArgs);
                            break;
                        }
                    case OperandType.InlineSwitch:
                        {
                            int count = BitConverter.ToInt32(il, pos);
                            pos += 4 + (count * 4);
                            break;
                        }
                    default:
                        throw new InvalidOperationException("Unsupported IL operand type: " + op.OperandType);
                }

                result.Add(new CodeInstruction(op, operand));
            }
            return result;
        }

        // =========================================================================
        // Suite 3: AttributionMath
        // =========================================================================

        private static ProcessorStep MakeStep(string id, float raw, float flat, float amp, float red)
        {
            ProcessorStep s = new ProcessorStep();
            s.SourceKey = id;
            s.SourceName = id;
            s.TechnicalName = id;
            s.Stage = TracePhase.Outgoing;
            s.RawFactor = raw;
            s.FlatDelta = flat;
            s.AmpFactor = amp;
            s.RedFactor = red;
            return s;
        }

        private static void RunSuite3_AttributionMath()
        {
            Test("FiveArgOverload_MatchesEightArgNeutralEntry", delegate
            {
                ProcessorStep[] steps = new[]
                {
                    MakeStep("raw", 1.25f, 0f, 1f, 1f),
                    MakeStep("flat", 1f, 40f, 1f, 1f),
                    MakeStep("amp", 1f, 0f, 1.5f, 1f),
                };
                float pre = (100f * 1.25f + 40f) * 1.5f; // 247.5
                float eff = pre * 0.8f; // 198.0

                StepAttribution[] out5 = new StepAttribution[steps.Length];
                StepAttribution[] out8 = new StepAttribution[steps.Length];
                AttributionMath.Compute(100f, pre, eff, steps, out5);
                AttributionMath.Compute(100f, 0f, 1f, 1f, pre, eff, steps, out8);

                for (int i = 0; i < steps.Length; i++)
                {
                    AssertNear(out8[i].CounterfactualDelta, out5[i].CounterfactualDelta, 1e-4, "5-arg vs 8-arg CF mismatch at " + i);
                    AssertNear(out8[i].ShapleyDelta, out5[i].ShapleyDelta, 1e-4, "5-arg vs 8-arg Shapley mismatch at " + i);
                    AssertNear(out8[i].EffectiveMultiplier, out5[i].EffectiveMultiplier, 1e-4, "5-arg vs 8-arg Mult mismatch at " + i);
                }
            });

            Test("PermutationInvariance_All24PermutationsExact", delegate
            {
                ProcessorStep[] baseSteps = new[]
                {
                    MakeStep("S0_Raw", 1.4f, 0f, 1f, 1f),
                    MakeStep("S1_Flat", 1f, 60f, 1f, 1f),
                    MakeStep("S2_Amp", 1f, 0f, 1.5f, 1f),
                    MakeStep("S3_Red", 1f, 0f, 1f, 0.8f),
                };

                float entryOrig = 100f;
                float entryFlat = 20f;
                float entryAmp = 1.25f;
                float entryRed = 0.9f;
                double entryMult = entryAmp * entryRed;
                double modelPre = (entryOrig * 1.4 + entryFlat + 60.0) * (entryMult * 1.5 * 0.8);
                double resolveRatio = 0.75;
                float pre = (float)modelPre;
                float eff = (float)(modelPre * resolveRatio);
                double expectedShapleySum = (modelPre - (entryOrig + entryFlat) * entryMult) * resolveRatio;

                StepAttribution[] reference = new StepAttribution[4];
                AttributionMath.Compute(entryOrig, entryFlat, entryAmp, entryRed, pre, eff, baseSteps, reference);

                int[] idx = { 0, 1, 2, 3 };
                int permCount = 0;
                do
                {
                    ProcessorStep[] perm = new ProcessorStep[4];
                    for (int i = 0; i < 4; i++) perm[i] = baseSteps[idx[i]];
                    StepAttribution[] attr = new StepAttribution[4];
                    AttributionMath.Compute(entryOrig, entryFlat, entryAmp, entryRed, pre, eff, perm, attr);

                    double shSum = 0.0;
                    for (int i = 0; i < 4; i++)
                    {
                        int origIndex = idx[i];
                        AssertNear(reference[origIndex].CounterfactualDelta, attr[i].CounterfactualDelta, 1e-3, "CF permutation invariance failed on perm #" + permCount);
                        AssertNear(reference[origIndex].ShapleyDelta, attr[i].ShapleyDelta, 1e-3, "Shapley permutation invariance failed on perm #" + permCount);
                        AssertNear(reference[origIndex].EffectiveMultiplier, attr[i].EffectiveMultiplier, 1e-5, "Mult permutation invariance failed on perm #" + permCount);
                        shSum += attr[i].ShapleyDelta;
                    }
                    AssertNear(expectedShapleySum, shSum, 1e-2, "Shapley sum conservation failed on perm #" + permCount);
                    permCount++;
                } while (NextPermutation(idx));

                AssertEqual(24, permCount, "Should have tested all 24 permutations.");
            });

            Test("EntryPreAmplification_EntryAmpAndEntryFlat", delegate
            {
                // entryOriginal=100, entryFlat=20, entryAmp=1.5, entryRed=0.8 -> baseInner=120, entryMult=1.2, basePre=144
                // Step: AmpFactor=2.0 -> modelPre = 120 * 1.2 * 2.0 = 288
                ProcessorStep[] steps1 = new[] { MakeStep("amp2", 1f, 0f, 2.0f, 1f) };
                StepAttribution[] out1 = new StepAttribution[1];
                AttributionMath.Compute(100f, 20f, 1.5f, 0.8f, 288f, 288f, steps1, out1);
                AssertNear(144.0, out1[0].CounterfactualDelta, 1e-3, "EntryAmp/EntryFlat CF mismatch.");
                AssertNear(144.0, out1[0].ShapleyDelta, 1e-3, "EntryAmp/EntryFlat Shapley mismatch.");

                // Step: Flat=+50 with entryAmp=2.0 -> modelPre = (100+20+50)*2 = 340, without = 240 -> delta=100
                ProcessorStep[] steps2 = new[] { MakeStep("flat50", 1f, 50f, 1f, 1f) };
                StepAttribution[] out2 = new StepAttribution[1];
                AttributionMath.Compute(100f, 20f, 2.0f, 1.0f, 340f, 340f, steps2, out2);
                AssertNear(100.0, out2[0].CounterfactualDelta, 1e-3, "Flat step under entryAmp=2 should gain 100.");
                AssertNear(100.0, out2[0].ShapleyDelta, 1e-3, "Flat step Shapley under entryAmp=2 should gain 100.");
            });

            Test("RawFactor_OnlyMultipliesEntryOriginal_NotFlats", delegate
            {
                // D_pre = (100 * 2.0 + 50 + 100) * 1 = 350 (NOT (100+50+100)*2 = 500)
                ProcessorStep[] steps = new[]
                {
                    MakeStep("raw2", 2.0f, 0f, 1f, 1f),
                    MakeStep("flat100", 1f, 100f, 1f, 1f),
                };
                StepAttribution[] attr = new StepAttribution[2];
                AttributionMath.Compute(100f, 50f, 1f, 1f, 350f, 350f, steps, attr);

                // Removing raw2 -> 100*1 + 50 + 100 = 250 -> CF = 100
                // Removing flat100 -> 100*2 + 50 = 250 -> CF = 100
                AssertNear(100.0, attr[0].CounterfactualDelta, 1e-3, "RawFactor CF must not multiply flats.");
                AssertNear(100.0, attr[1].CounterfactualDelta, 1e-3, "FlatDelta CF mismatch.");
                AssertNear(100.0, attr[0].ShapleyDelta, 1e-3, "RawFactor Shapley mismatch.");
                AssertNear(100.0, attr[1].ShapleyDelta, 1e-3, "FlatDelta Shapley mismatch.");
            });

            Test("SymmetricFlatTimesMult_ShapleySplit", delegate
            {
                // entryOriginal=100, flat=+100, amp=2.0 -> base=100, final=(100+100)*2=400, gain=300
                // CF(flat) = 400 - 200 = 200, CF(amp) = 400 - 200 = 200
                // Shapley(flat) = 150, Shapley(amp) = 150, sum = 300
                ProcessorStep[] steps = new[]
                {
                    MakeStep("flat100", 1f, 100f, 1f, 1f),
                    MakeStep("amp2", 1f, 0f, 2.0f, 1f),
                };
                StepAttribution[] attr = new StepAttribution[2];
                AttributionMath.Compute(100f, 400f, 400f, steps, attr);

                AssertNear(200.0, attr[0].CounterfactualDelta, 1e-3, "Flat CF should be 200.");
                AssertNear(200.0, attr[1].CounterfactualDelta, 1e-3, "Amp CF should be 200.");
                AssertNear(150.0, attr[0].ShapleyDelta, 1e-3, "Symmetric flat*mult Shapley(flat) should be 150.");
                AssertNear(150.0, attr[1].ShapleyDelta, 1e-3, "Symmetric flat*mult Shapley(amp) should be 150.");
                AssertNear(300.0, attr[0].ShapleyDelta + attr[1].ShapleyDelta, 1e-3, "Shapley sum should equal exact total gain 300.");
            });

            Test("ZeroingSteps_SingleAndDoubleZero", delegate
            {
                // Single RedFactor=0 with AmpFactor=2 -> removing zero step restores 200 -> CF=-200, Shapley=-200
                ProcessorStep[] steps1 = new[]
                {
                    MakeStep("amp2", 1f, 0f, 2f, 1f),
                    MakeStep("zeroRed", 1f, 0f, 1f, 0f),
                };
                StepAttribution[] out1 = new StepAttribution[2];
                AttributionMath.Compute(100f, 0f, 0f, steps1, out1);
                AssertNear(0.0, out1[0].CounterfactualDelta, 1e-3, "Non-zero amp step CF under zeroing should be 0.");
                AssertNear(-200.0, out1[1].CounterfactualDelta, 1e-3, "Single zeroing step CF should be -200.");
                AssertNear(-200.0, out1[1].ShapleyDelta, 1e-3, "Single zeroing step Shapley should be -200.");

                // Single RawFactor=0 -> CF=-100, Shapley=-100
                ProcessorStep[] steps2 = new[] { MakeStep("zeroRaw", 0f, 0f, 1f, 1f) };
                StepAttribution[] out2 = new StepAttribution[1];
                AttributionMath.Compute(100f, 0f, 0f, steps2, out2);
                AssertNear(-100.0, out2[0].CounterfactualDelta, 1e-3, "RawFactor=0 CF should be -100.");
                AssertNear(-100.0, out2[0].ShapleyDelta, 1e-3, "RawFactor=0 Shapley should be -100.");

                // Two simultaneous zeroing steps -> CF=0 each, Shapley splits -100 evenly (-50 each)
                ProcessorStep[] steps3 = new[]
                {
                    MakeStep("zeroA", 1f, 0f, 1f, 0f),
                    MakeStep("zeroB", 1f, 0f, 1f, 0f),
                };
                StepAttribution[] out3 = new StepAttribution[2];
                AttributionMath.Compute(100f, 0f, 0f, steps3, out3);
                AssertNear(0.0, out3[0].CounterfactualDelta, 1e-3, "Double-zero CF[0] should be 0.");
                AssertNear(0.0, out3[1].CounterfactualDelta, 1e-3, "Double-zero CF[1] should be 0.");
                AssertNear(-50.0, out3[0].ShapleyDelta, 1e-3, "Double-zero Shapley[0] should be -50.");
                AssertNear(-50.0, out3[1].ShapleyDelta, 1e-3, "Double-zero Shapley[1] should be -50.");
            });

            Test("NegativeArmor6x_NoUpperClamp", delegate
            {
                // entryOriginal=100, Amp=1.5 -> preDefense=150; negative armor resolves 6x -> effectiveDamage=900
                // Removing Amp=1.5 drops preDefense by 50 -> resolved loss = 50 * 6 = 300!
                ProcessorStep[] steps = new[] { MakeStep("amp15", 1f, 0f, 1.5f, 1f) };
                StepAttribution[] attr = new StepAttribution[1];
                AttributionMath.Compute(100f, 150f, 900f, steps, attr);

                AssertNear(300.0, attr[0].CounterfactualDelta, 1e-3, "Negative armor 6x CF must NOT be clamped to 1x.");
                AssertNear(300.0, attr[0].ShapleyDelta, 1e-3, "Negative armor 6x Shapley must NOT be clamped to 1x.");
                AssertNear(1.5, attr[0].EffectiveMultiplier, 1e-5, "EffectiveMultiplier should be 1.5.");
            });
        }

        private static bool NextPermutation(int[] a)
        {
            int i = a.Length - 2;
            while (i >= 0 && a[i] >= a[i + 1]) i--;
            if (i < 0) return false;
            int j = a.Length - 1;
            while (a[j] <= a[i]) j--;
            int t = a[i];
            a[i] = a[j];
            a[j] = t;
            Array.Reverse(a, i + 1, a.Length - i - 1);
            return true;
        }

        // =========================================================================
        // Suite 4: CombatClock
        // =========================================================================

        private static void RunSuite4_CombatClock()
        {
            Test("Fractional5sWindowDps_Exact", delegate
            {
                CombatClock clk = new CombatClock();
                clk.Reset(10.0f);
                clk.RecordDamageAt(10.2f, 100f);
                clk.RecordDamageAt(11.3f, 100f);
                clk.RecordDamageAt(12.4f, 100f);
                clk.RecordDamageAt(13.5f, 100f);
                clk.RecordDamageAt(14.1f, 50f);

                // At t=14.5: buckets 10..14 sum = 450, effectiveWindow = (5 - 1) + 0.5 = 4.5s -> 100 DPS
                AssertNear(100.0, clk.GetWindowDps(14.5f, 5), 1e-3, "5s fractional window DPS at 14.5s should be 100.");
                // At t=14.0: effectiveWindow = 4.0s -> 450 / 4.0 = 112.5 DPS
                AssertNear(112.5, clk.GetWindowDps(14.0f, 5), 1e-3, "5s window DPS at 14.0s should be 112.5.");
                // At t=15.5: buckets 11..15 sum = 350, effectiveWindow = 4.5s -> 77.7778 DPS
                AssertNear(350.0 / 4.5, clk.GetWindowDps(15.5f, 5), 1e-2, "5s window DPS after second 10 ages out.");
            });

            Test("Tail1_5s_And_ClearTail", delegate
            {
                AssertNear(1.5, CombatClock.CombatTailSeconds, 1e-5, "CombatTailSeconds constant must be 1.5f.");
                CombatClock clk = new CombatClock();
                clk.Reset(1.0f);
                clk.RecordDamageAt(1.0f, 100f);

                // Within 1.5s tail (1.5 - 1.0 = 0.5 <= 1.5)
                clk.Tick(1.5f, false, false);
                AssertNear(0.5, clk.ActiveCombatSeconds, 1e-4, "Tail should advance ActiveCombatSeconds at +0.5s.");

                // At exact tail boundary (2.5 - 1.0 = 1.5 <= 1.5)
                clk.Tick(2.5f, false, false);
                AssertNear(1.5, clk.ActiveCombatSeconds, 1e-4, "Tail should advance ActiveCombatSeconds up to 1.5s.");

                // Past tail boundary (3.0 - 1.0 = 2.0 > 1.5)
                clk.Tick(3.0f, false, false);
                AssertNear(1.5, clk.ActiveCombatSeconds, 1e-4, "ActiveCombatSeconds must stop advancing past 1.5s tail.");
                AssertNear(2.0, clk.ScopeSeconds, 1e-4, "ScopeSeconds should still advance out of combat.");

                // ClearTail immediately terminates tail even at +0.2s after damage
                clk.Tick(4.0f, false, false);
                clk.Tick(5.0f, false, false);
                clk.RecordDamageAt(5.0f, 100f);
                clk.ClearTail();
                clk.Tick(5.2f, false, false);
                AssertNear(1.5, clk.ActiveCombatSeconds, 1e-4, "ClearTail() must immediately prevent tail advancement.");
            });

            Test("PauseFreeze_StopsBothClocksWithoutUnpauseJump", delegate
            {
                CombatClock clk = new CombatClock();
                clk.Reset(10.0f);
                clk.Tick(11.0f, true, false);
                AssertNear(1.0, clk.ActiveCombatSeconds, 1e-4, "Pre-pause active time should be 1s.");
                AssertNear(1.0, clk.ScopeSeconds, 1e-4, "Pre-pause scope time should be 1s.");

                // Paused for 2 seconds in small steps
                clk.Tick(12.0f, true, true);
                clk.Tick(13.0f, true, true);
                AssertNear(1.0, clk.ActiveCombatSeconds, 1e-4, "Paused tick must freeze ActiveCombatSeconds.");
                AssertNear(1.0, clk.ScopeSeconds, 1e-4, "Paused tick must freeze ScopeSeconds.");

                // Resume for 0.5s: must advance ONLY 0.5s (not 2.5s!)
                clk.Tick(13.5f, true, false);
                AssertNear(1.5, clk.ActiveCombatSeconds, 1e-4, "Unpause must not accumulate paused time.");
                AssertNear(1.5, clk.ScopeSeconds, 1e-4, "Unpause ScopeSeconds must advance only 0.5s.");
            });

            Test("Timeline30sBuckets_RingWrapAndOrder", delegate
            {
                CombatClock clk = new CombatClock();
                clk.Reset(100f);
                for (int sec = 100; sec <= 135; sec++)
                {
                    clk.RecordDamageAt(sec + 0.25f, sec * 10f);
                }

                float[] dest = new float[30];
                clk.CopyRecentBuckets(135.4f, dest);
                // Oldest bucket = 135 - 29 = 106, newest = 135; wrapped 100..105 must be overwritten (not accumulated!)
                AssertNear(1060.0, dest[0], 1e-3, "Oldest 30s bucket should correspond to sec 106.");
                AssertNear(1300.0, dest[24], 1e-3, "Wrapped bucket sec 130 must overwrite sec 100 without summing.");
                AssertNear(1350.0, dest[29], 1e-3, "Newest 30s bucket should correspond to sec 135.");

                // Restore preserves clocks cleanly
                clk.Restore(200f, 45.5f, 90.25f);
                AssertNear(45.5, clk.ActiveCombatSeconds, 1e-4, "Restore ActiveCombatSeconds mismatch.");
                AssertNear(90.25, clk.ScopeSeconds, 1e-4, "Restore ScopeSeconds mismatch.");
            });
        }

        // =========================================================================
        // Suite 5: ExpressionMath
        // =========================================================================

        private static void RunSuite5_ExpressionMath()
        {
            Test("PrecedenceAssociativityParensUnaryAndResolver", delegate
            {
                float v;
                AssertTrue(ExpressionMath.TryEvaluate("2 + 3 * 4", out v), "2+3*4 failed.");
                AssertNear(14.0, v, 1e-5, "2+3*4 should be 14.");

                AssertTrue(ExpressionMath.TryEvaluate("(2 + 3) * (10 - 6) / 2", out v), "Parens failed.");
                AssertNear(10.0, v, 1e-5, "(2+3)*(10-6)/2 should be 10.");

                AssertTrue(ExpressionMath.TryEvaluate("10 - 3 - 2", out v), "Left-assoc minus failed.");
                AssertNear(5.0, v, 1e-5, "10-3-2 should be 5.");

                AssertTrue(ExpressionMath.TryEvaluate("24 / 6 / 2", out v), "Left-assoc div failed.");
                AssertNear(2.0, v, 1e-5, "24/6/2 should be 2.");

                AssertTrue(ExpressionMath.TryEvaluate("-5 + --4 * +3", out v), "Unary failed.");
                AssertNear(7.0, v, 1e-5, "-5 + (--4)*3 should be 7.");

                AssertTrue(ExpressionMath.TryEvaluate("-(2 + 3) * -4.5 + 1.5e1", out v), "Unary+sci failed.");
                AssertNear(37.5, v, 1e-4, "-(2+3)*-4.5+1.5e1 should be 37.5.");

                Func<string, float?> resolver = delegate(string tok)
                {
                    if (tok == "ad") return 120f;
                    if (tok == "ap") return 80f;
                    return null;
                };
                AssertTrue(ExpressionMath.TryEvaluate("ad * 1.5 + ap * 0.5", resolver, out v), "Resolver eval failed.");
                AssertNear(220.0, v, 1e-4, "ad*1.5 + ap*0.5 should be 220.");
            });

            Test("ErrorRejection_MalformedDivZeroOverflowAndDepth", delegate
            {
                float v;
                AssertFalse(ExpressionMath.TryEvaluate(null, out v), "null must fail.");
                AssertFalse(ExpressionMath.TryEvaluate("", out v), "empty must fail.");
                AssertFalse(ExpressionMath.TryEvaluate("   ", out v), "whitespace must fail.");
                AssertFalse(ExpressionMath.TryEvaluate("10 / 0", out v), "div by 0 must fail.");
                AssertFalse(ExpressionMath.TryEvaluate("10 / (3 - 3)", out v), "div by expr 0 must fail.");
                AssertFalse(ExpressionMath.TryEvaluate("(2 + 3", out v), "unclosed paren must fail.");
                AssertFalse(ExpressionMath.TryEvaluate("2 + 3)", out v), "extra close paren must fail.");
                AssertFalse(ExpressionMath.TryEvaluate("()", out v), "empty parens must fail.");
                AssertFalse(ExpressionMath.TryEvaluate("2 + 3 junk", out v), "trailing token must fail.");
                AssertFalse(ExpressionMath.TryEvaluate("unknownVar + 1", out v), "unknown ident without resolver must fail.");
                AssertFalse(ExpressionMath.TryEvaluate("x", delegate { return float.NaN; }, out v), "NaN from resolver must fail.");
                AssertFalse(ExpressionMath.TryEvaluate("x", delegate { return float.PositiveInfinity; }, out v), "Infinity from resolver must fail.");
                AssertFalse(ExpressionMath.TryEvaluate(new string('1', 513), out v), ">512 chars must fail.");
                AssertFalse(ExpressionMath.TryEvaluate(new string('-', 40) + "1", out v), "depth >32 unary must fail.");
            });
        }

        // =========================================================================
        // Suite 6: GemRegistry 105/105 Bijection & Contracts
        // =========================================================================

        private static void RunSuite6_GemRegistry()
        {
            Assembly contentsAsm = typeof(Gem_C_Sulfur).Assembly;
            Assembly coreAsm = typeof(Gem).Assembly;

            Dictionary<string, Type> contentsTypes = new Dictionary<string, Type>(StringComparer.Ordinal);
            Dictionary<string, Type> gemTypesInDll = new Dictionary<string, Type>(StringComparer.Ordinal);
            Type[] allContents = contentsAsm.GetTypes();
            for (int i = 0; i < allContents.Length; i++)
            {
                Type t = allContents[i];
                if (!contentsTypes.ContainsKey(t.Name)) contentsTypes[t.Name] = t;
                if (!t.IsAbstract && typeof(Gem).IsAssignableFrom(t))
                {
                    gemTypesInDll[t.Name] = t;
                }
            }

            Dictionary<string, Type> coreTypes = new Dictionary<string, Type>(StringComparer.Ordinal);
            Type[] allCore = coreAsm.GetTypes();
            for (int i = 0; i < allCore.Length; i++)
            {
                Type t = allCore[i];
                if (!coreTypes.ContainsKey(t.Name)) coreTypes[t.Name] = t;
            }

            Func<string, Type> findType = delegate(string name)
            {
                Type found;
                if (contentsTypes.TryGetValue(name, out found)) return found;
                if (coreTypes.TryGetValue(name, out found)) return found;
                return null;
            };

            Test("Bijective105of105_MatchAgainstDewContentsDll", delegate
            {
                AssertEqual(105, gemTypesInDll.Count, "Dew.Contents.dll concrete Gem subclass count should be 105.");
                AssertEqual(105, GemRegistry.Count, "GemRegistry.Count should be 105.");

                List<string> missingInRegistry = new List<string>();
                foreach (string name in gemTypesInDll.Keys)
                {
                    if (GemRegistry.GetDescriptor(name) == null) missingInRegistry.Add(name);
                }

                List<string> extraInRegistry = new List<string>();
                foreach (GemDescriptor desc in GemRegistry.GetAllDescriptors())
                {
                    if (!gemTypesInDll.ContainsKey(desc.GemTypeName)) extraInRegistry.Add(desc.GemTypeName);
                }

                AssertEqual(0, missingInRegistry.Count, "Missing in GemRegistry: " + string.Join(", ", missingInRegistry.ToArray()));
                AssertEqual(0, extraInRegistry.Count, "Extra in GemRegistry (not in Dew.Contents.dll): " + string.Join(", ", extraInRegistry.ToArray()));
            });

            Test("ScopeClassifications_GlobalHybridSlotLocal", delegate
            {
                string[] globals =
                {
                    "Gem_L_Perfect", "Gem_L_Supersymmetry", "Gem_E_Domination", "Gem_E_Crimson",
                    "Gem_E_Reflex", "Gem_R_Shock", "Gem_R_Snow", "Gem_R_Spiral", "Gem_U_SoulPrison", "Gem_L_MetalCrystal"
                };
                for (int i = 0; i < globals.Length; i++)
                {
                    AssertEqual(GemEffectScope.Global, GemRegistry.GetScope(globals[i]), globals[i] + " must be Global.");
                    AssertTrue(GemRegistry.IsGlobalOnly(globals[i]), globals[i] + " IsGlobalOnly must be true.");
                    AssertTrue(GemRegistry.HasGlobalEffect(globals[i]), globals[i] + " HasGlobalEffect must be true.");
                }

                string[] hybrids =
                {
                    "Gem_C_Sulfur", "Gem_C_Vengeance", "Gem_E_Apathy", "Gem_E_Might", "Gem_E_Fangs",
                    "Gem_E_Metal", "Gem_E_Predation", "Gem_E_Thunder", "Gem_E_Twilight", "Gem_L_DivineFaith",
                    "Gem_L_Embertail", "Gem_L_Paranoia", "Gem_R_Crucible", "Gem_R_Flow", "Gem_R_Frost",
                    "Gem_R_Glass", "Gem_R_Hedgehog", "Gem_R_Momentum", "Gem_R_Panic", "Gem_R_Slippery", "Gem_U_GlacialCore"
                };
                for (int i = 0; i < hybrids.Length; i++)
                {
                    AssertEqual(GemEffectScope.Hybrid, GemRegistry.GetScope(hybrids[i]), hybrids[i] + " must be Hybrid.");
                    AssertFalse(GemRegistry.IsGlobalOnly(hybrids[i]), hybrids[i] + " IsGlobalOnly must be false (still socket-sensitive).");
                    AssertTrue(GemRegistry.HasGlobalEffect(hybrids[i]), hybrids[i] + " HasGlobalEffect must be true.");
                }

                string[] slotLocals =
                {
                    "Gem_C_Efficiency", "Gem_C_Talc", "Gem_C_Shatter", "Gem_C_Guidance",
                    "Gem_E_Blossom", "Gem_E_Inversion", "Gem_E_Virtuousness", "Gem_R_Ricochet",
                    "Gem_R_Blade", "Gem_R_Lightweight", "Gem_U_EternalFlame"
                };
                for (int i = 0; i < slotLocals.Length; i++)
                {
                    AssertEqual(GemEffectScope.SlotLocal, GemRegistry.GetScope(slotLocals[i]), slotLocals[i] + " must be SlotLocal.");
                    AssertFalse(GemRegistry.IsGlobalOnly(slotLocals[i]), slotLocals[i] + " IsGlobalOnly must be false.");
                    AssertFalse(GemRegistry.HasGlobalEffect(slotLocals[i]), slotLocals[i] + " HasGlobalEffect must be false.");
                }

                AssertEqual(GemEffectScope.SlotLocal, GemRegistry.GetScope("Gem_Unknown_Fake"), "Unknown gem should default to SlotLocal.");
            });

            Test("CompanionPrefabsAndFields_ExistOnTargetTypes", delegate
            {
                List<string> missing = new List<string>();
                foreach (GemDescriptor d in GemRegistry.GetAllDescriptors())
                {
                    Type gemType = findType(d.GemTypeName);
                    if (gemType == null)
                    {
                        missing.Add(d.GemTypeName + " (type missing)");
                        continue;
                    }

                    CheckTypeAndField(findType, gemType, d.ProcPrefabType, d.ProcDamageField, d.GemTypeName + ".ProcDamage", missing);
                    CheckTypeAndField(findType, gemType, d.ProcPrefabType, d.ProcSecondaryDamageField, d.GemTypeName + ".ProcSecondaryDamage", missing);
                    CheckTypeAndField(findType, gemType, null, d.ProcCountFieldOnGem, d.GemTypeName + ".ProcCount", missing);
                    CheckTypeAndField(findType, gemType, d.CooldownCompanionType, d.CooldownField, d.GemTypeName + ".Cooldown", missing);
                    CheckTypeAndField(findType, gemType, null, d.ModifierField, d.GemTypeName + ".Modifier", missing);
                    CheckTypeAndField(findType, gemType, null, d.ModifierSecondaryField, d.GemTypeName + ".ModifierSecondary", missing);
                    CheckTypeAndField(findType, gemType, d.HealPrefabType, d.HealField, d.GemTypeName + ".Heal", missing);
                    CheckTypeAndField(findType, gemType, d.ShieldPrefabType, d.ShieldField, d.GemTypeName + ".Shield", missing);
                    CheckTypeAndField(findType, gemType, d.BuffPrefabType, d.BuffField, d.GemTypeName + ".Buff", missing);
                }

                AssertEqual(0, missing.Count, "Broken GemRegistry prefab/field links: " + string.Join("; ", missing.ToArray()));
            });

            Test("NonOffensiveFieldExclusions_BlockDefensiveAndCostFields", delegate
            {
                AssertTrue(GemRegistry.IsNonOffensiveField("Gem_E_Domination", "critAmpMaxValue"), "critAmpMaxValue must be excluded.");
                AssertTrue(GemRegistry.IsNonOffensiveField("Gem_L_Supersymmetry", "castDamageHpRatio"), "castDamageHpRatio must be excluded.");
                AssertTrue(GemRegistry.IsNonOffensiveField("Gem_E_Flexibility", "dmgDivideAmount"), "dmgDivideAmount must be excluded.");
                AssertTrue(GemRegistry.IsNonOffensiveField("Gem_L_SuppressedArcanum", "currentHpSacrificeRatio"), "currentHpSacrificeRatio must be excluded.");
                AssertTrue(GemRegistry.IsNonOffensiveField("Gem_E_Inversion", "cooldownAmp"), "cooldownAmp must be excluded.");
                AssertTrue(GemRegistry.IsNonOffensiveField("Gem_C_Guidance", "healAmp"), "healAmp must be excluded.");
                AssertTrue(GemRegistry.IsNonOffensiveField("Gem_C_Sulfur", "fireAmpBonus"), "fireAmpBonus must be excluded.");
                AssertTrue(GemRegistry.IsNonOffensiveField("Gem_C_Sulfur", ""), "empty field must be excluded.");

                AssertFalse(GemRegistry.IsNonOffensiveField("Gem_C_Sulfur", "ampAmount"), "ampAmount is offensive and must NOT be excluded.");
                AssertFalse(GemRegistry.IsNonOffensiveField("Gem_C_Talc", "addedDamage"), "addedDamage is offensive and must NOT be excluded.");
                AssertFalse(GemRegistry.IsNonOffensiveField("Gem_E_Might", "dmgAmpPerUnitHealth"), "dmgAmpPerUnitHealth is offensive and must NOT be excluded.");
                AssertFalse(GemRegistry.IsNonOffensiveField("Gem_R_Blade", "dmgFactor"), "dmgFactor is offensive and must NOT be excluded.");
            });
        }

        private static void CheckTypeAndField(
            Func<string, Type> findType,
            Type gemType,
            string companionTypeName,
            string fieldName,
            string label,
            List<string> missing)
        {
            Type target = gemType;
            if (!string.IsNullOrEmpty(companionTypeName))
            {
                target = findType(companionTypeName);
                if (target == null)
                {
                    missing.Add(label + ": companion type '" + companionTypeName + "' not found");
                    return;
                }
            }
            if (string.IsNullOrEmpty(fieldName)) return;
            if (FindFieldRecursive(target, fieldName) == null && FindPropertyRecursive(target, fieldName) == null)
            {
                missing.Add(label + ": member '" + fieldName + "' not found on " + target.Name);
            }
        }

        // =========================================================================
        // Suite 7: NativeStatProjector
        // =========================================================================

        private static void RunSuite7_NativeStatProjector()
        {
            Test("CalculateBonusHealth_NormalAndSupersymmetry", delegate
            {
                // Normal hero: base=500, flat=+200, pct=+25% -> maxHealth=(500+200)*1.25 = 875 -> bonusHp = 375
                BonusStats normalBonus = new BonusStats();
                normalBonus.maxHealthFlat = 200f;
                normalBonus.maxHealthPercentage = 25f;
                float normalHp = NativeStatProjector.CalculateBonusHealth(875f, 500f, normalBonus);
                AssertNear(375.0, normalHp, 1e-3, "Normal CalculateBonusHealth mismatch.");

                // Under Gem_L_Supersymmetry: maxHealth overridden to 1f, flat bonus HP = 300 must be preserved!
                BonusStats ssBonus = new BonusStats();
                ssBonus.maxHealthFlat = 300f;
                ssBonus.maxHealthPercentage = 0f;
                float ssHp = NativeStatProjector.CalculateBonusHealth(1f, 500f, ssBonus);
                AssertNear(300.0, ssHp, 1e-3, "Supersymmetry CalculateBonusHealth must preserve maxHealthFlat.");

                // Under Supersymmetry with both flat and percentage bonus
                BonusStats ssBoth = new BonusStats();
                ssBoth.maxHealthFlat = 300f;
                ssBoth.maxHealthPercentage = 50f;
                float ssBothHp = NativeStatProjector.CalculateBonusHealth(1f, 500f, ssBoth);
                AssertNear(300.0 + (1.0 / 3.0), ssBothHp, 1e-3, "Supersymmetry with flat+pct mismatch.");

                // Degenerate negative percentage (pctFactor <= 0): graceful fallback, no NaN/Infinity
                BonusStats badPct = new BonusStats();
                badPct.maxHealthPercentage = -100f;
                float fallbackHp = NativeStatProjector.CalculateBonusHealth(400f, 300f, badPct);
                AssertNear(100.0, fallbackHp, 1e-3, "Degenerate pctFactor should safely fall back.");

                // Null EntityStatus fallback
                FinalStats fs = new FinalStats();
                fs.maxHealth = 900f;
                fs.maxHealthWithoutBonus = 500f;
                AssertNear(400.0, NativeStatProjector.GetEffectiveBonusHealth(null, fs), 1e-3, "GetEffectiveBonusHealth(null) mismatch.");

                // Zero delta helper
                AssertTrue(NativeStatProjector.IsZeroDelta(default(BonusStats)), "default BonusStats must be zero delta.");
                BonusStats nonZero = new BonusStats();
                nonZero.abilityPowerFlat = 10f;
                AssertFalse(NativeStatProjector.IsZeroDelta(nonZero), "Non-zero BonusStats must return false.");
            });

            Test("FinalStatsProcessors_ReflectionBindingsAndDeltaProjection", delegate
            {
                Type projType = typeof(NativeStatProjector);
                BindingFlags sFlags = BindingFlags.Static | BindingFlags.NonPublic;

                string[] expectedFields =
                {
                    "VesperRatioField",
                    "YubarRatioField",
                    "KillingFlowRatioField",
                    "AnnihilationAtkSpdField",
                    "CetusAmpField",
                };
                for (int i = 0; i < expectedFields.Length; i++)
                {
                    FieldInfo staticField = projType.GetField(expectedFields[i], sFlags);
                    AssertNotNull(staticField, "NativeStatProjector missing static binding field: " + expectedFields[i]);
                    FieldInfo bound = staticField.GetValue(null) as FieldInfo;
                    AssertNotNull(bound, "NativeStatProjector." + expectedFields[i] + " resolved to null against Dew.Contents.dll!");
                }

                // Verify ApplySimulatedDelta enforces Supersymmetry maxHealth=1f without mutating liveCurrent
                MethodInfo applyDelta = projType.GetMethod("ApplySimulatedDelta", sFlags);
                AssertNotNull(applyDelta, "NativeStatProjector.ApplySimulatedDelta not found.");

                FinalStats live = new FinalStats();
                live.attackDamage = 100f;
                live.abilityPower = 120f;
                live.maxHealth = 600f;
                live.maxHealthWithoutBonus = 500f;

                FinalStats simCur = live;
                FinalStats simNext = live;
                simNext.attackDamage = 135f;
                simNext.maxHealth = 750f;

                FinalStats normalRes = (FinalStats)applyDelta.Invoke(null, new object[] { live, simCur, simNext, false });
                AssertNear(135.0, normalRes.attackDamage, 1e-3, "ApplySimulatedDelta AD mismatch.");
                AssertNear(750.0, normalRes.maxHealth, 1e-3, "ApplySimulatedDelta normal maxHealth mismatch.");

                FinalStats ssRes = (FinalStats)applyDelta.Invoke(null, new object[] { live, simCur, simNext, true });
                AssertNear(1.0, ssRes.maxHealth, 1e-3, "ApplySimulatedDelta under Supersymmetry must keep maxHealth == 1f.");
                AssertNear(135.0, ssRes.attackDamage, 1e-3, "ApplySimulatedDelta AD under Supersymmetry mismatch.");
            });
        }

        // =========================================================================
        // Suite 8: LoadoutEpochTracker & EmpiricalImpactSolver
        // =========================================================================

        private static void RunSuite8_EpochAndEmpiricalSolver()
        {
            Test("BilinearScaling_EliminatesJensenCovarianceBias", delegate
            {
                SlotEpochStats slot = new SlotEpochStats();

                // Hit A: Base=100, AP=1.0, Extra=1.0, LevelingMode=1, AddedMultPerLevel=0.2
                ScalingVector a = new ScalingVector();
                a.HasData = true;
                a.BaseCoeff = 100f;
                a.ApCoeff = 1.0f;
                a.ExtraMultiplier = 1.0f;
                a.LevelingMode = 1;
                a.AddedMultPerLevel = 0.2f;

                // Hit B: Base=50, AP=2.0, Extra=3.0, LevelingMode=1, AddedMultPerLevel=0.5
                ScalingVector b = new ScalingVector();
                b.HasData = true;
                b.BaseCoeff = 50f;
                b.ApCoeff = 2.0f;
                b.ExtraMultiplier = 3.0f;
                b.LevelingMode = 1;
                b.AddedMultPerLevel = 0.5f;

                slot.AddScaling(a);
                slot.AddScaling(b);

                FinalStats stats = new FinalStats();
                stats.abilityPower = 100f;
                stats.maxHealth = 500f;
                stats.maxHealthWithoutBonus = 500f;

                // At L=1: HitA = (100+100)*1 = 200; HitB = (50+200)*3 = 750; exact mean = 475
                float m1;
                AssertTrue(slot.TryEvaluateMeanBase(1, stats, out m1), "TryEvaluateMeanBase(L=1) failed.");
                AssertNear(475.0, m1, 1e-2, "Bilinear mean at L=1 mismatch.");

                // At L=5 (s=4): HitA = 200*1*(1+0.8) = 360; HitB = 250*3*(1+2.0) = 2250; exact mean = 1305
                // (Naive Jensen avg(e)*avg(a) would give 2.0*0.35=0.7 instead of avg(e*a)=0.85 -> wrong!)
                float m5;
                AssertTrue(slot.TryEvaluateMeanBase(5, stats, out m5), "TryEvaluateMeanBase(L=5) failed.");
                AssertNear(1305.0, m5, 1e-2, "Bilinear mean at L=5 must match exact covariance-free mean 1305.");

                // Non-leveling mode (LevelingMode == 0) ignores AddedMultPerLevel
                SlotEpochStats flatSlot = new SlotEpochStats();
                ScalingVector flatSv = a;
                flatSv.LevelingMode = 0;
                flatSlot.AddScaling(flatSv);
                float f1;
                float f5;
                AssertTrue(flatSlot.TryEvaluateMeanBase(1, stats, out f1), "Flat leveling L=1 eval failed.");
                AssertTrue(flatSlot.TryEvaluateMeanBase(5, stats, out f5), "Flat leveling L=5 eval failed.");
                AssertNear(f1, f5, 1e-4, "LevelingMode==0 should not scale with level.");
            });

            Test("PerSlotActiveSeconds_DpsNormalizedSharesAfterResetSlot", delegate
            {
                // Q ran for 110s at 100 DPS (11,000 dmg); W was ResetSlot'd and ran 10s at 100 DPS (1,000 dmg).
                // True DPS share of W is 100 / (100 + 100) = 50% (NOT 1000 / 12000 = 8.33%!).
                PlayerEpochState state = new PlayerEpochState();
                state.PlayerKey = "steam:1";
                state.ActiveCombatSeconds = 110f;

                SlotEpochStats q = new SlotEpochStats();
                q.Slot = SkillSlotIds.Q;
                q.SkillKey = "St_Q";
                q.SkillLevel = 2;
                q.SlotActiveSeconds = 100f;
                q.DirectDamage = 10000f;
                q.PostArmorDirect = 10000f;
                q.DirectHits = 100;
                q.TotalHits = 100;
                state.Slots[SkillSlotIds.Q] = q;

                SlotEpochStats wOld = new SlotEpochStats();
                wOld.Slot = SkillSlotIds.W;
                wOld.SkillKey = "St_W_Old";
                wOld.SlotActiveSeconds = 100f;
                wOld.DirectDamage = 10000f;
                wOld.PostArmorDirect = 10000f;
                state.Slots[SkillSlotIds.W] = wOld;
                state.TotalBuildDamage = 20000f;
                state.TotalBuildPostArmorDamage = 20000f;

                // Reset ONLY slot W
                state.ResetSlot(SkillSlotIds.W);
                AssertFalse(state.Slots.ContainsKey(SkillSlotIds.W), "ResetSlot must remove slot W.");
                AssertNear(10000.0, state.TotalBuildPostArmorDamage, 1e-3, "ResetSlot must subtract old slot damage.");

                // Advance 10s of combat: Q adds +1000 dmg (+10s -> 110s), new W gets 1000 dmg (10s)
                q.SlotActiveSeconds = 110f;
                q.DirectDamage = 11000f;
                q.PostArmorDirect = 11000f;

                SlotEpochStats wNew = new SlotEpochStats();
                wNew.Slot = SkillSlotIds.W;
                wNew.SkillKey = "St_W_New";
                wNew.SkillLevel = 1;
                wNew.SlotActiveSeconds = 10f;
                wNew.DirectDamage = 1000f;
                wNew.PostArmorDirect = 1000f;
                wNew.DirectHits = 10;
                wNew.TotalHits = 10;
                state.Slots[SkillSlotIds.W] = wNew;
                state.TotalBuildDamage = 12000f;
                state.TotalBuildPostArmorDamage = 12000f;

                PlayerEpochSnapshot snap = state.ToSnapshot();
                AssertNear(200.0, snap.CalibrationTotalBuildDps, 1e-2, "CalibrationTotalBuildDps should be 100 + 100 = 200 DPS.");

                ImpactReport rep = EmpiricalImpactSolver.SolveSkillUpgradeWithStats(
                    snap, SkillSlotIds.W, 1, 2, default(FinalStats), 5f, 5f, true, 1.20f, "Test W Upgrade");
                AssertNotNull(rep, "SolveSkillUpgradeWithStats returned null.");
                AssertTrue(rep.SlotOutputPercent.HasValue && rep.WholeBuildDpsPercent.HasValue, "Missing DPS percentages.");
                AssertNear(20.0, rep.SlotOutputPercent.Value, 1e-2, "Slot W upgrade should be +20%.");
                AssertNear(10.0, rep.WholeBuildDpsPercent.Value, 1e-2, "WholeBuildDpsPercent must use DPS-normalized 50% share (+10%, not +1.67%).");
            });

            Test("PartialCoverage_PlusCdr_MultiplicativeComposition", delegate
            {
                PlayerEpochSnapshot snap = MakeSingleSlotEpoch(SkillSlotIds.Q, 10000f, 10f, 100);
                GemEpochStats gs = new GemEpochStats();
                gs.GemKey = "Gem_L_Embertail@slot:0";
                gs.GemTypeName = "Gem_L_Embertail";
                gs.Slot = SkillSlotIds.Q;
                gs.AffectedHitDamage = 5000f;
                gs.PostArmorAffectedHitDamage = 5000f; // 50% coverage
                gs.AffectedHits = 50;
                gs.LogMultiplierSum = 50 * Math.Log(1.2);
                snap.Gems[gs.GemKey] = gs;

                GemUpgradeProfile prof = new GemUpgradeProfile();
                prof.GemKey = "Gem_L_Embertail";
                prof.RequiresCdr = true;
                prof.CurModValue = 0.0f;
                prof.NextModValue = 1.0f; // rMod = 2.0 -> slotMod = 1 + 0.5*(2-1) = 1.5
                prof.OldCdFactor = 1.0f;
                prof.NewCdFactor = 0.8f; // rGemCd = 1.25

                // Expected: 1.5 * 1.25 - 1 = +87.5% (NOT 50% + 25% = 75%)
                ImpactReport rep = EmpiricalImpactSolver.SolveGemUpgradeCore(
                    snap, "Gem_L_Embertail", SkillSlotIds.Q, default(ProjectedStats), false, 1f, 1f, prof, true, "Embertail");
                AssertNotNull(rep, "Partial coverage + CDR report was null.");
                AssertNear(87.5, rep.WholeBuildDpsPercent.Value, 1e-2, "Partial coverage * CDR must compose multiplicatively (+87.5%).");
                AssertNear(87.5, rep.SlotOutputPercent.Value, 1e-2, "Slot output % should be +87.5%.");
            });

            Test("Gem_C_Talc_8sInternalCooldownCadence", delegate
            {
                // 40s combat, 100 hits of 100 dmg each (10000 dmg, avgDirect = 100).
                // Talc +100 flat delta on 8s CD -> max 40/8 = 5 empowered hits -> fraction = 5/100 = 0.05 -> +5% DPS!
                PlayerEpochSnapshot snap = MakeSingleSlotEpoch(SkillSlotIds.Q, 10000f, 40f, 100);
                GemUpgradeProfile prof = new GemUpgradeProfile();
                prof.GemKey = "Gem_C_Talc";
                prof.InternalCooldownSeconds = 8f;
                prof.CurFlatBonus = 100f;
                prof.NextFlatBonus = 200f;

                ImpactReport rep = EmpiricalImpactSolver.SolveGemUpgradeCore(
                    snap, "Gem_C_Talc", SkillSlotIds.Q, default(ProjectedStats), false, 1f, 1f, prof, true, "Talc");
                AssertNotNull(rep, "Talc report was null.");
                AssertNear(5.0, rep.WholeBuildDpsPercent.Value, 1e-2, "Talc 8s CD cadence should yield +5% (not +100%).");

                // With explicit observed AffectedHits = 4 -> fraction = 4/100 = 0.04 -> +4%
                GemEpochStats talcGs = new GemEpochStats();
                talcGs.GemKey = "Gem_C_Talc@slot:0";
                talcGs.GemTypeName = "Gem_C_Talc";
                talcGs.Slot = SkillSlotIds.Q;
                talcGs.AffectedHits = 4;
                snap.Gems[talcGs.GemKey] = talcGs;

                ImpactReport repObs = EmpiricalImpactSolver.SolveGemUpgradeCore(
                    snap, "Gem_C_Talc", SkillSlotIds.Q, default(ProjectedStats), false, 1f, 1f, prof, true, "TalcObs");
                AssertNotNull(repObs, "Talc observed report was null.");
                AssertNear(4.0, repObs.WholeBuildDpsPercent.Value, 1e-2, "Talc with 4 observed empowered hits should yield +4%.");
            });

            Test("PureHealUpgrade_WholeBuildDpsPercentIsNull", delegate
            {
                PlayerEpochSnapshot snap = MakeSingleSlotEpoch(SkillSlotIds.Q, 10000f, 20f, 50);
                GemEpochStats healGs = new GemEpochStats();
                healGs.GemKey = "Gem_C_Regeneration@slot:0";
                healGs.GemTypeName = "Gem_C_Regeneration";
                healGs.Slot = SkillSlotIds.Q;
                healGs.EffectiveHealing = 800f;
                snap.Gems[healGs.GemKey] = healGs;

                GemUpgradeProfile prof = new GemUpgradeProfile();
                prof.GemKey = "Gem_C_Regeneration";
                prof.CurHealValue = 40f;
                prof.NextHealValue = 60f; // +50% heal

                ImpactReport rep = EmpiricalImpactSolver.SolveGemUpgradeCore(
                    snap, "Gem_C_Regeneration", SkillSlotIds.Q, default(ProjectedStats), false, 1f, 1f, prof, true, "Regen");
                AssertNotNull(rep, "Pure heal report should not be null.");
                AssertFalse(rep.WholeBuildDpsPercent.HasValue, "Pure heal upgrade MUST have WholeBuildDpsPercent == null (never 0%!).");
                AssertFalse(rep.SlotOutputPercent.HasValue, "Pure heal upgrade should have SlotOutputPercent == null.");
                AssertEqual(1, rep.PrimaryMetrics.Count, "Pure heal upgrade should emit healing metric.");
                AssertNear(1200.0, rep.PrimaryMetrics[0].Next, 1e-2, "Expected healing to scale from 800 to 1200.");
            });

            Test("GlobalScopeKey_RecordedAndSolvedAcrossAllSlots", delegate
            {
                LoadoutEpochTracker tracker = new LoadoutEpochTracker();

                // Record Slot Q damage with a global processor step (Gem_E_Apathy, IsGlobal = true)
                TelemetryDamageEvent evQ = MakeDamageEvent("steam:1", SkillSlotIds.Q, "St_Q", 1000f, 10f);
                ProcessorStep globalStep = MakeStep("gem:Gem_E_Apathy@global", 1f, 0f, 1f, 0.75f);
                globalStep.GemTypeName = "Gem_E_Apathy";
                globalStep.IsGlobal = true;
                evQ.Steps.Add(globalStep);
                StepAttribution[] attr = new[] { new StepAttribution { EffectiveMultiplier = 0.75f } };
                tracker.RecordDamage(evQ, attr);

                // Also record Slot W damage with same global processor
                TelemetryDamageEvent evW = MakeDamageEvent("steam:1", SkillSlotIds.W, "St_W", 1000f, 10f);
                evW.Steps.Add(globalStep);
                tracker.RecordDamage(evW, attr);

                List<PlayerEpochSnapshot> exported = tracker.ExportAllSnapshots();
                AssertEqual(1, exported.Count, "Expected 1 exported player epoch.");
                PlayerEpochSnapshot snap = exported[0];
                snap.ActiveCombatSeconds = 10f;
                snap.Slots[SkillSlotIds.Q].SlotActiveSeconds = 10f;
                snap.Slots[SkillSlotIds.W].SlotActiveSeconds = 10f;

                AssertTrue(snap.Gems.ContainsKey("Gem_E_Apathy@global"), "Global gem step must be keyed under '@global'.");
                AssertEqual(SkillSlotIds.Unknown, snap.Gems["Gem_E_Apathy@global"].Slot, "@global gem Slot must be Unknown.");

                // Solve upgrade when gem is socketed on Slot E (not Q or W): global coverage = 2000/2000 = 100%
                // Suppose reduction shifts from 0.25 -> 0.10 => factor 0.75 -> 0.90 => rMod = 1.20 (+20% across build!)
                GemUpgradeProfile prof = new GemUpgradeProfile();
                prof.GemKey = "Gem_E_Apathy";
                prof.Scope = GemEffectScope.Hybrid;
                prof.IsReductionMod = true;
                prof.CurModValue = 0.25f;
                prof.NextModValue = 0.10f;

                ImpactReport rep = EmpiricalImpactSolver.SolveGemUpgradeCore(
                    snap, "Gem_E_Apathy", SkillSlotIds.E, default(ProjectedStats), false, 1f, 1f, prof, true, "ApathyGlobal");
                AssertNotNull(rep, "@global gem report should not be null.");
                AssertNear(20.0, rep.WholeBuildDpsPercent.Value, 1e-2, "@global modifier should scale across all slots (+20%).");
            });

            Test("CanReceiveCdrFalse_BlocksCdrScaling", delegate
            {
                PlayerEpochSnapshot snap = MakeSingleSlotEpoch(SkillSlotIds.R, 10000f, 20f, 40);
                snap.SlotCanReceiveCdr[SkillSlotIds.R] = false;

                // Skill upgrade with ONLY cooldown improvement and canReceiveCdr=false -> null
                ImpactReport cdOnly = EmpiricalImpactSolver.SolveSkillUpgradeWithStats(
                    snap, SkillSlotIds.R, 1, 2, default(FinalStats), 20f, 10f, false, 1.0f, "R CD only");
                AssertTrue(cdOnly == null || Math.Abs(cdOnly.WholeBuildDpsPercent.GetValueOrDefault()) < 1e-4,
                    "Skill with canReceiveCdr=false must not gain DPS from cooldown change alone.");

                // Skill upgrade with +20% dmg AND 2x CD change, canReceiveCdr=false -> strictly +20%, CooldownChange==null
                ImpactReport dmgPlusCd = EmpiricalImpactSolver.SolveSkillUpgradeWithStats(
                    snap, SkillSlotIds.R, 1, 2, default(FinalStats), 20f, 10f, false, 1.20f, "R dmg+cd");
                AssertNotNull(dmgPlusCd, "R dmg+cd report should not be null.");
                AssertNull(dmgPlusCd.CooldownChange, "CooldownChange must be null when canReceiveCdr==false.");
                AssertNear(20.0, dmgPlusCd.WholeBuildDpsPercent.Value, 1e-2, "Expected strictly +20% (ignoring 2x CD).");

                // CDR-requiring gem (Efficiency) on slot with boundSlotCanCdr=false -> null
                GemUpgradeProfile effProf = new GemUpgradeProfile();
                effProf.GemKey = "Gem_C_Efficiency";
                effProf.RequiresCdr = true;
                effProf.OldCdFactor = 1.0f;
                effProf.NewCdFactor = 0.5f;
                ImpactReport gemRep = EmpiricalImpactSolver.SolveGemUpgradeCore(
                    snap, "Gem_C_Efficiency", SkillSlotIds.R, default(ProjectedStats), false, 1f, 1f, effProf, false, "EffOnR");
                AssertNull(gemRep, "RequiresCdr gem on canReceiveCdr==false slot must return null.");
            });

            Test("SchemaV3ToV4_BackfillsSlotActiveSeconds", delegate
            {
                PlayerEpochSnapshot v3Snap = new PlayerEpochSnapshot();
                v3Snap.PlayerKey = "steam:v3";
                v3Snap.ActiveCombatSeconds = 75f;
                v3Snap.TotalBuildDamage = 7500f;
                v3Snap.TotalBuildPostArmorDamage = 7500f;

                SlotEpochStats activeSlot = new SlotEpochStats();
                activeSlot.Slot = SkillSlotIds.Q;
                activeSlot.SkillKey = "St_Q";
                activeSlot.SlotActiveSeconds = 0f; // missing in v3!
                activeSlot.PostArmorDirect = 7500f;
                v3Snap.Slots[SkillSlotIds.Q] = activeSlot;

                SlotEpochStats emptySlot = new SlotEpochStats();
                emptySlot.Slot = SkillSlotIds.W;
                emptySlot.SkillKey = "St_W";
                emptySlot.SlotActiveSeconds = 0f;
                emptySlot.PostArmorDirect = 0f;
                v3Snap.Slots[SkillSlotIds.W] = emptySlot;

                LoadoutEpochTracker tracker = new LoadoutEpochTracker();
                tracker.RestoreSnapshots(new List<PlayerEpochSnapshot> { v3Snap }, 200f);
                List<PlayerEpochSnapshot> restored = tracker.ExportAllSnapshots();

                AssertEqual(1, restored.Count, "Expected 1 restored epoch.");
                AssertNear(75.0, restored[0].Slots[SkillSlotIds.Q].SlotActiveSeconds, 1e-3, "v3->v4 backfill must set active slot's SlotActiveSeconds = ActiveCombatSeconds.");
                AssertNear(0.0, restored[0].Slots[SkillSlotIds.W].SlotActiveSeconds, 1e-3, "Empty slot with 0 damage should remain 0s.");
            });
        }

        private static PlayerEpochSnapshot MakeSingleSlotEpoch(int slotId, float dmg, float activeSec, int hits)
        {
            PlayerEpochSnapshot snap = new PlayerEpochSnapshot();
            snap.PlayerKey = "steam:test";
            snap.ActiveCombatSeconds = activeSec;
            snap.TotalBuildDamage = dmg;
            snap.TotalBuildPostArmorDamage = dmg;

            SlotEpochStats s = new SlotEpochStats();
            s.Slot = slotId;
            s.SkillKey = "St_Test";
            s.SkillLevel = 1;
            s.SlotActiveSeconds = activeSec;
            s.DirectDamage = dmg;
            s.PostArmorDirect = dmg;
            s.DirectHits = hits;
            s.TotalHits = hits;
            snap.Slots[slotId] = s;
            snap.SlotCanReceiveCdr[slotId] = true;
            return snap;
        }

        private static TelemetryDamageEvent MakeDamageEvent(string playerKey, int slot, string skillKey, float dmg, float time)
        {
            TelemetryDamageEvent ev = new TelemetryDamageEvent();
            ev.GameTime = time;
            ev.EffectiveDamage = dmg;
            ev.PostArmorDamage = dmg;
            ev.PreDefenseDamage = dmg;
            ev.HealthDamage = dmg;
            ev.EntryOriginalAmount = dmg;
            ev.Source = new SourceIdentity();
            ev.Source.PlayerKey = playerKey;
            ev.Source.PlayerName = "Hero1";
            ev.Source.SkillKey = skillKey;
            ev.Source.SkillName = skillKey;
            ev.Source.SkillSlot = slot;
            ev.Source.SkillLevel = 1;
            ev.Source.RootSkillKey = skillKey;
            ev.Source.RootSkillName = skillKey;
            ev.Source.RootSkillSlot = slot;
            return ev;
        }

        // =========================================================================
        // Suite 9: ColdStartSolver & GemCatalogAnalyzer
        // =========================================================================

        private static void RunSuite9_ColdStartSolver()
        {
            Test("NoElementAmpMultiplierInflation", delegate
            {
                MethodInfo oldMethod = typeof(ColdStartSolver).GetMethod(
                    "ElementAmpMultiplier",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                AssertNull(oldMethod, "ColdStartSolver must NOT have removed ElementAmpMultiplier inflation helper.");

                ColdStartHitResult fireRes = ColdStartSolver.SimulateHit(100f, GemRegistry.ElementFire, false, new List<ColdStartGemSpec>());
                AssertTrue(fireRes.Complete, "Fire hit simulation failed.");
                AssertNear(100.0, fireRes.PrimaryDamage, 1e-4, "Direct Fire hit must NOT be inflated.");
                AssertNear(100.0, fireRes.TotalDamage, 1e-4, "Direct Fire total damage must be 100.");
            });

            Test("Might_MaxHealthAmpWithoutPercentDivisor", delegate
            {
                Gem_E_Might might = CreateAliveUnityMock<Gem_E_Might>();
                SetField(might, "unitHealthAmount", 100f);
                SetField(might, "dmgAmpPerUnitHealth", MakeScaling(0.05f, 0f, 0f, LevelScaling.NoScaling));

                FinalStats stats = new FinalStats();
                stats.maxHealth = 1000f;
                stats.maxHealthWithoutBonus = 500f;

                GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(might, 100, 200, stats, stats, null, null);
                AssertTrue(prof.CurModValue.HasValue, "Gem_E_Might CurModValue should be populated.");
                // (1000 / 100) * 0.05 = 0.50 (NOT 0.005!)
                AssertNear(0.50, prof.CurModValue.Value, 1e-4, "Gem_E_Might amp must be (maxHealth/unit)*dmgAmp without *0.01f.");

                ColdStartGemSpec spec = new ColdStartGemSpec();
                spec.Key = "Gem_E_Might";
                spec.AmpFactor = 1f + prof.CurModValue.Value;
                ColdStartHitResult sim = ColdStartSolver.SimulateHit(100f, -1, false, new[] { spec });
                AssertNear(150.0, sim.TotalDamage, 1e-3, "Might +50% amp on 100 base should deal 150.");
            });

            Test("Blossom_ReductionAndHealRatio", delegate
            {
                Gem_E_Blossom blossom = CreateAliveUnityMock<Gem_E_Blossom>();
                SetField(blossom, "damageReduction", 0.70f);
                SetField(blossom, "conversionRatio", MakeScaling(0.40f, 0f, 0f, LevelScaling.NoScaling));

                GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(blossom, 100, 200, default(FinalStats), default(FinalStats), null, null);
                AssertTrue(prof.IsReductionMod, "Blossom must be marked IsReductionMod.");
                AssertTrue(prof.IsRepeatModifier, "Blossom must be marked IsRepeatModifier.");
                AssertNear(0.70, prof.CurModValue.Value, 1e-4, "Blossom damageReduction mismatch.");
                AssertNear(0.40, prof.CurHealValue.Value, 1e-4, "Blossom conversionRatio heal value mismatch.");

                ColdStartGemSpec spec = new ColdStartGemSpec();
                spec.Key = "Gem_E_Blossom";
                spec.RedFactor = 1f - prof.CurModValue.Value; // 0.30
                spec.HealRatio = prof.CurHealValue.Value; // 0.40
                spec.IsRepeatModifier = true;
                ColdStartHitResult res = ColdStartSolver.SimulateHit(100f, -1, false, new[] { spec });
                AssertNear(30.0, res.PrimaryDamage, 1e-3, "Blossom -70% dmg reduction on 100 should deal 30.");
                AssertNear(12.0, res.SelfHealing, 1e-3, "Blossom 40% heal conversion of 30 dmg should heal 12.");
            });

            Test("Guidance_ExcessOnlyShieldConversion", delegate
            {
                Gem_C_Guidance guidance = CreateAliveUnityMock<Gem_C_Guidance>();
                SetField(guidance, "healAmp", MakeScaling(0.50f, 0f, 0f, LevelScaling.NoScaling));
                SetField(guidance, "shieldRatio", 0.80f);

                GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(guidance, 100, 100, default(FinalStats), default(FinalStats), null, null);
                AssertTrue(prof.HealIsExcessOnly, "Guidance must set HealIsExcessOnly=true.");
                AssertNear(0.50, prof.CurHealValue.Value, 1e-4, "Guidance healAmp mismatch.");
                AssertNear(0.80, prof.CurShieldValue.Value, 1e-4, "Guidance shieldRatio mismatch.");

                ColdStartGemSpec clem = new ColdStartGemSpec();
                clem.Key = "Gem_E_Clemency";
                clem.HealRatio = 0.50f; // 100 dmg -> 50 base heal

                ColdStartGemSpec guid = new ColdStartGemSpec();
                guid.Key = "Gem_C_Guidance";
                guid.HealAmp = prof.CurHealValue.Value; // 50 * 1.5 = 75 heal
                guid.ShieldRatio = prof.CurShieldValue.Value; // 0.80
                guid.HealIsExcessOnly = true; // 35% excess = 26.25 -> 26.25 * 0.80 = 21.0 shield

                ColdStartHitResult res = ColdStartSolver.SimulateHit(100f, -1, false, new[] { clem, guid });
                AssertNear(75.0, res.SelfHealing, 1e-3, "Guidance amplified heal should be 75.");
                AssertNear(21.0, res.ShieldGranted, 1e-3, "Guidance excess-only shield should be 75 * 0.35 * 0.80 = 21.");
            });

            Test("Inversion_CooldownAmpIncreasesCooldown", delegate
            {
                Gem_E_Inversion inv = CreateAliveUnityMock<Gem_E_Inversion>();
                SetField(inv, "dmgAmp", MakeScaling(0.80f, 0f, 0f, LevelScaling.NoScaling));
                SetField(inv, "cooldownAmp", MakeScaling(0.50f, 0f, 0f, LevelScaling.NoScaling));

                GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(inv, 100, 100, default(FinalStats), default(FinalStats), null, null);
                AssertEqual(GemRegistry.ElementInvert, prof.ConvertElement, "Inversion ConvertElement should be ElementInvert (-2).");
                AssertNear(0.80, prof.CurModValue.Value, 1e-4, "Inversion dmgAmp mismatch.");
                AssertTrue(prof.OldCdFactor.HasValue, "Inversion OldCdFactor missing.");
                AssertNear(1.50, prof.OldCdFactor.Value, 1e-4, "Inversion cooldown factor must be 1f + cooldownAmp (1.50).");
            });

            Test("Virtuousness_IsUtilityChargeOnly", delegate
            {
                Gem_E_Virtuousness virt = CreateAliveUnityMock<Gem_E_Virtuousness>();
                SetField(virt, "requiredQualityPerCharge", 150);

                GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(virt, 100, 200, default(FinalStats), default(FinalStats), null, null);
                AssertTrue(prof.IsBurstChargeOnly, "Virtuousness must set IsBurstChargeOnly=true.");
                AssertFalse(prof.OldCdFactor.HasValue, "Virtuousness must NOT fabricate OldCdFactor.");
                AssertEqual(1, prof.AddedChargesCur, "Virtuousness at Q100 should add 1 charge.");
                AssertEqual(2, prof.AddedChargesNext, "Virtuousness at Q200 should add 2 charges.");

                ImpactReport rep = ColdStartSolver.SolveGemUpgrade(null, virt, 100, 200, default(ProjectedStats), prof, null);
                AssertNotNull(rep, "Virtuousness tier-crossing report should not be null.");
                AssertTrue(rep.IsUtilityChargeOnly, "Report must set IsUtilityChargeOnly=true.");
                AssertFalse(rep.WholeBuildDpsPercent.HasValue, "Virtuousness must NOT fabricate WholeBuildDpsPercent.");
                AssertFalse(rep.SlotOutputPercent.HasValue, "Virtuousness must NOT fabricate SlotOutputPercent.");
                AssertEqual(1, rep.PrimaryMetrics.Count, "Virtuousness should emit bonus charge metric.");

                // Same tier (Q50 -> Q100, still 1 charge) -> null
                GemUpgradeProfile sameTier = GemCatalogAnalyzer.Analyze(virt, 50, 100, default(FinalStats), default(FinalStats), null, null);
                ImpactReport noChange = ColdStartSolver.SolveGemUpgrade(null, virt, 50, 100, default(ProjectedStats), sameTier, null);
                AssertNull(noChange, "Virtuousness upgrade within same charge tier should return null.");
            });

            Test("Ricochet_ChanceTimesRatio", delegate
            {
                Gem_R_Ricochet rico = CreateAliveUnityMock<Gem_R_Ricochet>();
                Ai_Gem_R_Ricochet aiRico = CreateAliveUnityMock<Ai_Gem_R_Ricochet>();
                SetField(aiRico, "ricochetRatio", MakeScaling(0.60f, 0f, 0f, LevelScaling.NoScaling));

                FieldInfo cacheField = typeof(NativeExpressionEvaluator).GetField("ResourceCache", BindingFlags.Static | BindingFlags.NonPublic);
                AssertNotNull(cacheField, "NativeExpressionEvaluator.ResourceCache not found.");
                Dictionary<string, object> cache = cacheField.GetValue(null) as Dictionary<string, object>;
                AssertNotNull(cache, "ResourceCache dictionary null.");

                try
                {
                    cache["Ai_Gem_R_Ricochet"] = aiRico;

                    // Q100: p = 1 - 1/(1+1) = 0.50 -> procValue = 0.60 * 0.50 = 0.30
                    // Q300: p = 1 - 1/(1+3) = 0.75 -> procValue = 0.60 * 0.75 = 0.45
                    GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(rico, 100, 300, default(FinalStats), default(FinalStats), null, null);
                    AssertNear(0.60, prof.CurRawProcRatio.Value, 1e-4, "Ricochet raw ratio should be 0.60.");
                    AssertNear(0.50, prof.CurProcProb, 1e-4, "Ricochet Q100 chance should be 0.50.");
                    AssertNear(0.30, prof.CurProcValue.Value, 1e-4, "Ricochet Q100 chance*ratio should be 0.30.");
                    AssertNear(0.45, prof.NextProcValue.Value, 1e-4, "Ricochet Q300 chance*ratio should be 0.45.");

                    ColdStartGemSpec spec = new ColdStartGemSpec();
                    spec.Key = "Gem_R_Ricochet";
                    spec.IsAmountChain = true;
                    spec.IsOtherTarget = true;
                    spec.Ratio = prof.CurRawProcRatio.Value;
                    spec.ProcProb = prof.CurProcProb;

                    ColdStartHitResult twoT = ColdStartSolver.SimulateHit(100f, -1, true, new[] { spec });
                    AssertNear(100.0, twoT.PrimaryDamage, 1e-3, "Ricochet primary damage mismatch.");
                    AssertNear(30.0, twoT.NearbyDamage, 1e-3, "Ricochet nearby damage should be 100 * 0.60 * 0.50 = 30.");

                    ColdStartHitResult oneT = ColdStartSolver.SimulateHit(100f, -1, false, new[] { spec });
                    AssertNear(0.0, oneT.NearbyDamage, 1e-3, "Ricochet with single target should have 0 nearby damage.");
                }
                finally
                {
                    NativeExpressionEvaluator.ClearResourceCache();
                }
            });

            Test("AntiRecursion_BitmaskTerminationAndSafetyCaps", delegate
            {
                // 1) Mutual damage chain (Pain + Ricochet) terminates via Reacted bitmask
                ColdStartGemSpec pain = new ColdStartGemSpec { Key = "Gem_E_Pain", IsAmountChain = true, IsOtherTarget = true, Ratio = 0.5f };
                ColdStartGemSpec rico = new ColdStartGemSpec { Key = "Gem_R_Ricochet", IsAmountChain = true, IsOtherTarget = true, Ratio = 0.5f };
                ColdStartHitResult dmgLoop = ColdStartSolver.SimulateHit(100f, -1, true, new[] { pain, rico });
                AssertTrue(dmgLoop.Complete, "Pain+Ricochet should terminate cleanly.");
                AssertEqual(5, dmgLoop.Events, "Expected 5 events (seed + 2 + 2).");
                AssertNear(150.0, dmgLoop.PrimaryDamage, 1e-3, "Primary damage should be 100 + 25 + 25 = 150.");
                AssertNear(100.0, dmgLoop.NearbyDamage, 1e-3, "Nearby damage should be 50 + 50 = 100.");

                // 2) Heal <-> Shield feedback loop (Clemency -> Guidance -> Glass -> Guidance blocked)
                ColdStartGemSpec clem = new ColdStartGemSpec { Key = "Gem_E_Clemency", HealRatio = 0.5f };
                ColdStartGemSpec guid = new ColdStartGemSpec { Key = "Gem_C_Guidance", ShieldRatio = 0.8f, HealIsExcessOnly = false };
                ColdStartGemSpec glass = new ColdStartGemSpec { Key = "Gem_R_Glass", HealRatio = 0.5f };
                ColdStartHitResult hsLoop = ColdStartSolver.SimulateHit(100f, -1, false, new[] { clem, guid, glass });
                AssertTrue(hsLoop.Complete, "Clemency+Guidance+Glass feedback loop must terminate via Reacted bitmask.");
                AssertTrue(hsLoop.SelfHealing > 50f && hsLoop.ShieldGranted > 0f, "Expected both heal and shield events.");

                // 3) >256 events safety cap returns Complete=false without hanging
                List<ColdStartGemSpec> explosive = new List<ColdStartGemSpec>();
                for (int i = 0; i < 10; i++)
                {
                    explosive.Add(new ColdStartGemSpec { Key = "Chain_" + i, IsAmountChain = true, IsOtherTarget = false, Ratio = 0.5f });
                }
                ColdStartHitResult capped = ColdStartSolver.SimulateHit(100f, -1, false, explosive);
                AssertFalse(capped.Complete, "Chain exceeding 256 events must abort with Complete=false.");

                // 4) Invalid inputs (>32 gems or NaN seed)
                ColdStartHitResult badSeed = ColdStartSolver.SimulateHit(float.NaN, -1, false, new List<ColdStartGemSpec>());
                AssertFalse(badSeed.Complete, "NaN seed must return Complete=false.");
            });
        }

        // =========================================================================
        // Suite 10: CombatSyncProtocol v7 & SyncChunkReassembler
        // =========================================================================

        private static void RunSuite10_CombatSyncProtocol()
        {
            Test("ScopesV8RoundTrip_BossTtkLastBossIsSelfDamageValidMultCount", delegate
            {
                AssertEqual(8, CombatSyncProtocol.ProtocolVersion, "CombatSyncProtocol.ProtocolVersion must be 8.");
                AssertEqual(40000, CombatSyncProtocol.MaxChunkChars, "MaxChunkChars must be 40000.");

                ScopeSnapshot run = new ScopeSnapshot();
                run.Summary = new ScopeSummary();
                run.Summary.Scope = ScopeKeys.Run;
                run.Summary.EffectiveDamage = 123456.5f;
                run.Summary.BossDamage = 55000f;
                run.Summary.BossCombatSeconds = 42.75f;
                run.Summary.HealthDamage = 110000f;
                run.Summary.ShieldDamage = 13456.5f;
                run.Summary.OverkillDamage = 2500f;
                run.Summary.AttemptedDamage = 140000f;
                run.Summary.ArmorPrevented = 15000f;
                run.Summary.ImmunityPrevented = 1543.5f;
                run.Summary.EffectiveHealing = 8400f;
                run.Summary.Overhealing = 1200f;
                run.Summary.SelfHealing = 6000f;
                run.Summary.AllyHealing = 2400f;
                run.Summary.ShieldGranted = 5000f;
                run.Summary.ShieldAbsorbed = 4200f;
                run.Summary.DamageTaken = 9100f;
                run.Summary.Attempts = 320;
                run.Summary.Hits = 300;
                run.Summary.Crits = 90;
                run.Summary.ActiveCombatSeconds = 95.5f;
                run.Summary.WindowDps = 1850.25f;
                run.LastBossName = "Primus Boss (世界首领)";
                run.TimelineBuckets = new float[30];
                for (int i = 0; i < 30; i++) run.TimelineBuckets[i] = i * 100f;

                ModifierAttributionRow modRow = new ModifierAttributionRow();
                modRow.Key = "steam:1\u001fSt_Q\u001fgem:Gem_C_Sulfur@slot:0\u001fOutgoing";
                modRow.PlayerKey = "steam:1";
                modRow.PlayerName = "Hero";
                modRow.SkillKey = "St_Q";
                modRow.SkillName = "Fireball";
                modRow.SourceKey = "gem:Gem_C_Sulfur@slot:0";
                modRow.SourceName = "Sulfur";
                modRow.TechnicalName = "Gem_C_Sulfur";
                modRow.Stage = "Outgoing";
                modRow.Count = 12;
                modRow.ValidMultCount = 9;
                modRow.CounterfactualDelta = 4200f;
                modRow.ShapleyDelta = 3800f;
                modRow.LogMultiplierSum = 9 * Math.Log(1.5);
                run.Modifiers.Add(modRow);

                SupportRow selfRow = new SupportRow();
                selfRow.Key = "steam:1\u001f__taken\u001fself\u001fGem_E_Overload";
                selfRow.PlayerKey = "steam:1";
                selfRow.PlayerName = "Hero";
                selfRow.SkillKey = "Gem_E_Overload";
                selfRow.IsTakenRow = true;
                selfRow.IsSelfDamage = true;
                selfRow.SourceName = "Overload";
                selfRow.TechnicalName = "Gem_E_Overload";
                selfRow.DamageTaken = 750f;
                run.Support.Add(selfRow);

                string encoded = CombatSyncProtocol.EncodeScopes(new[] { run });
                ScopeSnapshot[] decoded = CombatSyncProtocol.DecodeScopes(encoded);
                AssertEqual(1, decoded.Length, "Expected 1 decoded scope.");
                ScopeSnapshot d = decoded[0];
                AssertEqual(ScopeKeys.Run, d.Summary.Scope, "Scope key mismatch.");
                AssertNear(42.75, d.Summary.BossCombatSeconds, 1e-4, "BossCombatSeconds mismatch.");
                AssertNear(42.75, d.Summary.BossTtkSeconds, 1e-4, "BossTtkSeconds property mismatch.");
                AssertEqual("Primus Boss (世界首领)", d.LastBossName, "LastBossName UTF-8 round-trip mismatch.");
                AssertEqual(30, d.TimelineBuckets.Length, "TimelineBuckets length mismatch.");
                AssertNear(2900.0, d.TimelineBuckets[29], 1e-3, "TimelineBuckets[29] mismatch.");

                AssertEqual(1, d.Modifiers.Count, "Modifier row count mismatch.");
                AssertEqual(12, d.Modifiers[0].Count, "Modifier Count mismatch.");
                AssertEqual(9, d.Modifiers[0].ValidMultCount, "Modifier ValidMultCount mismatch.");
                AssertNear(1.5, d.Modifiers[0].GeometricMeanMultiplier, 1e-4, "GeometricMeanMultiplier must divide by ValidMultCount (9), not Count (12).");

                AssertEqual(1, d.Support.Count, "Support row count mismatch.");
                AssertTrue(d.Support[0].IsTakenRow, "SupportRow.IsTakenRow mismatch.");
                AssertTrue(d.Support[0].IsSelfDamage, "SupportRow.IsSelfDamage v8 round-trip mismatch.");
                AssertNear(750.0, d.Support[0].DamageTaken, 1e-3, "SupportRow.DamageTaken mismatch.");
            });

            Test("EpochV8RoundTrip_SlotActiveSecondsBilinearAndOptionAFields", delegate
            {
                PlayerEpochSnapshot ep = new PlayerEpochSnapshot();
                ep.PlayerKey = "steam:999";
                ep.Fingerprint = "Hero_Mist|0:St_Q|1:St_W";
                ep.EpochVersion = 8;
                ep.ActiveCombatSeconds = 123.5f;
                ep.TotalBuildDamage = 50000f;
                ep.TotalBuildPostArmorDamage = 48000f;
                ep.TotalBuildHealing = 3000f;
                ep.TotalBuildShield = 1500f;
                ep.GlobalPeriodicDamage = 3200f;
                ep.PostArmorGlobalPeriodicDamage = 3100f;
                ep.PostArmorBurnTotal = 1800f;
                ep.DarkAmpAffectedDamage = 2600f;
                ep.DarkAmpUnampedBase = 2000f;
                ep.LightAmpAffectedDamage = 1500f;
                ep.LightAmpUnampedBase = 1200f;

                SlotEpochStats s0 = new SlotEpochStats();
                s0.Slot = SkillSlotIds.Q;
                s0.SkillKey = "St_Q";
                s0.SkillLevel = 4;
                s0.SlotActiveSeconds = 123.5f;
                s0.DirectDamage = 40000f;
                s0.PostArmorDirect = 39000f;
                s0.IcdProcDamage = 2100f;
                s0.BurnDamage = 1400f;
                s0.PostArmorIcdProc = 2000f;
                s0.PostArmorBurn = 1350f;
                s0.ObservedCasts = 67;
                s0.ScalingSamples = 15;
                s0.SumApW = 12.345;
                s0.SumApWL = 2.469;
                ep.Slots[SkillSlotIds.Q] = s0;

                SlotEpochStats s1 = new SlotEpochStats();
                s1.Slot = SkillSlotIds.W;
                s1.SkillKey = "St_W";
                s1.SkillLevel = 2;
                s1.SlotActiveSeconds = 18.25f;
                s1.DirectDamage = 10000f;
                s1.PostArmorDirect = 9000f;
                ep.Slots[SkillSlotIds.W] = s1;

                GemEpochStats g = new GemEpochStats();
                g.GemKey = "Gem_E_Apathy@global";
                g.GemTypeName = "Gem_E_Apathy";
                g.Slot = SkillSlotIds.Unknown;
                g.AffectedHits = 42;
                g.LogMultiplierSum = 42 * Math.Log(0.75);
                g.PostArmorAffectedUnampedBase = 9500f;
                g.PostArmorAffectedDirectDamage = 7125f;
                g.PostArmorAffectedDirectUnampedBase = 9500f;
                g.PostArmorFlatCounterfactualSum = 640f;
                g.ObservedEffectiveLevel = 201;
                g.ScalingSamples = 12;
                g.SumApW = 7.5;
                g.SumApWL = 1.25;
                ep.Gems[g.GemKey] = g;

                ep.ServerRuntimeValues["Gem_L_DivineFaith@slot:0:stack"] = 28f;
                ep.SlotCanReceiveCdr[SkillSlotIds.Q] = true;
                ep.SlotCanReceiveCdr[SkillSlotIds.R] = false;

                PlayerEpochSnapshot dec = CombatSyncProtocol.DecodeEpoch(CombatSyncProtocol.EncodeEpoch(ep));
                AssertEqual(ep.PlayerKey, dec.PlayerKey, "Epoch PlayerKey mismatch.");
                AssertEqual(ep.EpochVersion, dec.EpochVersion, "EpochVersion mismatch.");
                AssertNear(3100.0, dec.PostArmorGlobalPeriodicDamage, 1e-3, "PostArmorGlobalPeriodicDamage v8 mismatch.");
                AssertNear(1800.0, dec.PostArmorBurnTotal, 1e-3, "PostArmorBurnTotal v8 mismatch.");
                AssertNear(2600.0, dec.DarkAmpAffectedDamage, 1e-3, "DarkAmpAffectedDamage v8 mismatch.");
                AssertNear(2000.0, dec.DarkAmpUnampedBase, 1e-3, "DarkAmpUnampedBase v8 mismatch.");
                AssertNear(1500.0, dec.LightAmpAffectedDamage, 1e-3, "LightAmpAffectedDamage v8 mismatch.");
                AssertNear(1200.0, dec.LightAmpUnampedBase, 1e-3, "LightAmpUnampedBase v8 mismatch.");
                AssertNear(123.5, dec.Slots[SkillSlotIds.Q].SlotActiveSeconds, 1e-4, "Slot Q SlotActiveSeconds mismatch.");
                AssertNear(2000.0, dec.Slots[SkillSlotIds.Q].PostArmorIcdProc, 1e-3, "Slot Q PostArmorIcdProc v8 mismatch.");
                AssertNear(1350.0, dec.Slots[SkillSlotIds.Q].PostArmorBurn, 1e-3, "Slot Q PostArmorBurn v8 mismatch.");
                AssertEqual(67, dec.Slots[SkillSlotIds.Q].ObservedCasts, "Slot Q ObservedCasts v8 mismatch.");
                AssertNear(18.25, dec.Slots[SkillSlotIds.W].SlotActiveSeconds, 1e-4, "Slot W SlotActiveSeconds mismatch.");
                AssertNear(12.345, dec.Slots[SkillSlotIds.Q].SumApW, 1e-9, "Bilinear SumApW mismatch.");
                AssertNear(2.469, dec.Slots[SkillSlotIds.Q].SumApWL, 1e-9, "Bilinear SumApWL mismatch.");
                AssertTrue(dec.Gems.ContainsKey("Gem_E_Apathy@global"), "Global gem key lost on round-trip.");
                GemEpochStats decG = dec.Gems["Gem_E_Apathy@global"];
                AssertNear(9500.0, decG.PostArmorAffectedUnampedBase, 1e-3, "Gem PostArmorAffectedUnampedBase v8 mismatch.");
                AssertNear(640.0, decG.PostArmorFlatCounterfactualSum, 1e-3, "Gem PostArmorFlatCounterfactualSum v8 mismatch.");
                AssertEqual(201, decG.ObservedEffectiveLevel, "Gem ObservedEffectiveLevel v8 mismatch.");
                AssertEqual(12, decG.ScalingSamples, "Gem ScalingSamples v8 mismatch.");
                AssertNear(7.5, decG.SumApW, 1e-9, "Gem SumApW v8 mismatch.");
                AssertNear(1.25, decG.SumApWL, 1e-9, "Gem SumApWL v8 mismatch.");
                AssertNear(28.0, dec.ServerRuntimeValues["Gem_L_DivineFaith@slot:0:stack"], 1e-4, "ServerRuntimeValues mismatch.");
                AssertTrue(dec.SlotCanReceiveCdr[SkillSlotIds.Q], "Slot Q CDR flag mismatch.");
                AssertFalse(dec.SlotCanReceiveCdr[SkillSlotIds.R], "Slot R CDR flag mismatch.");
            });

            Test("CompactEncountersAndBossTtkRoundTrip", delegate
            {
                ScopeSnapshot bigSnap = new ScopeSnapshot();
                bigSnap.Summary = new ScopeSummary { Scope = ScopeKeys.Room, EffectiveDamage = 99999f, BossCombatSeconds = 37.5f };
                bigSnap.LastBossName = "Nyx";
                for (int i = 0; i < 40; i++)
                {
                    bigSnap.Damage.Add(new DamageSourceRow { Key = "d" + i, EffectiveDamage = i * 100f });
                }
                for (int i = 0; i < 80; i++)
                {
                    bigSnap.Slots.Add(new CausalSlotRow { Key = "s" + i, DirectDamage = i * 50f });
                }
                for (int i = 0; i < 50; i++)
                {
                    bigSnap.Modifiers.Add(new ModifierAttributionRow { Key = "m" + i, CounterfactualDelta = i * 10f });
                }
                for (int i = 0; i < 35; i++)
                {
                    bigSnap.Support.Add(new SupportRow { Key = "p" + i, EffectiveHeal = i * 20f });
                }

                EncounterRecord rec = new EncounterRecord();
                rec.Id = 3;
                rec.Label = "Nyx";
                rec.ZoneIndex = 2;
                rec.RoomIndex = 5;
                rec.HasBoss = true;
                rec.BossName = "Nyx";
                rec.BossTtkSeconds = 37.5f;
                rec.ActiveCombatSeconds = 40f;
                rec.TotalDamage = 99999f;
                rec.BossDamage = 88888f;
                rec.ActiveDps = 2500f;
                rec.Snapshot = bigSnap;

                List<EncounterRecord> decoded = CombatSyncProtocol.DecodeEncounters(
                    CombatSyncProtocol.EncodeEncounters(new List<EncounterRecord> { rec }));

                AssertEqual(1, decoded.Count, "Decoded encounters count mismatch.");
                AssertEqual(3, decoded[0].Id, "Encounter Id mismatch.");
                AssertTrue(decoded[0].HasBoss, "Encounter HasBoss mismatch.");
                AssertEqual("Nyx", decoded[0].BossName, "Encounter BossName mismatch.");
                AssertNear(37.5, decoded[0].BossTtkSeconds, 1e-4, "Encounter BossTtkSeconds mismatch.");
                // Verify compact caps (24 / 64 / 32 / 20) and descending top-k retention
                AssertEqual(24, decoded[0].Snapshot.Damage.Count, "Compact encounter Damage rows cap should be 24.");
                AssertEqual(64, decoded[0].Snapshot.Slots.Count, "Compact encounter Slot rows cap should be 64.");
                AssertEqual(32, decoded[0].Snapshot.Modifiers.Count, "Compact encounter Modifier rows cap should be 32.");
                AssertEqual(20, decoded[0].Snapshot.Support.Count, "Compact encounter Support rows cap should be 20.");
                AssertNear(3900.0, decoded[0].Snapshot.Damage[0].EffectiveDamage, 1e-2, "Top damage row should be preserved first.");
            });

            Test("DeathRecapsV7RoundTrip", delegate
            {
                DeathRecapRecord r = new DeathRecapRecord();
                r.Id = 2;
                r.GameTime = 412.5f;
                r.PlayerKey = "steam:42";
                r.PlayerName = "Aurena";
                r.ZoneIndex = 3;
                r.RoomIndex = 7;
                r.KillerName = "Belphomet";
                r.TotalWindowDamage = 1350f;
                r.Events.Add(new DeathRecapEvent
                {
                    GameTime = 410.0f,
                    SourceKey = "Gem_E_Overload",
                    SourceName = "Overload",
                    Damage = 350f,
                    IsSelfDamage = true,
                    IsFatal = false,
                    HpAfter = 1000f,
                });
                r.Events.Add(new DeathRecapEvent
                {
                    GameTime = 412.5f,
                    SourceKey = "Mon_Boss_Slam",
                    SourceName = "Belphomet Slam",
                    Damage = 1000f,
                    IsSelfDamage = false,
                    IsFatal = true,
                    HpAfter = 0f,
                });

                List<DeathRecapRecord> dec = CombatSyncProtocol.DecodeDeathRecaps(
                    CombatSyncProtocol.EncodeDeathRecaps(new List<DeathRecapRecord> { r }));
                AssertEqual(1, dec.Count, "DeathRecaps count mismatch.");
                AssertEqual("Belphomet", dec[0].KillerName, "KillerName mismatch.");
                AssertEqual(2, dec[0].Events.Count, "DeathRecap events count mismatch.");
                AssertTrue(dec[0].Events[0].IsSelfDamage && !dec[0].Events[0].IsFatal, "First death event flags mismatch.");
                AssertTrue(!dec[0].Events[1].IsSelfDamage && dec[0].Events[1].IsFatal, "Fatal death event flags mismatch.");
                AssertNear(0.0, dec[0].Events[1].HpAfter, 1e-4, "Fatal event HpAfter should be 0.");
            });

            Test("Chunk175KB_Split40KB_OutOfOrderDuplicateAndTimeoutReassembler", delegate
            {
                // Build deterministic 175,000-character payload -> ceil(175000 / 40000) = 5 chunks
                StringBuilder sb = new StringBuilder(175000);
                for (int i = 0; i < 175000; i++)
                {
                    sb.Append((char)('A' + (i % 26)));
                }
                string payload = sb.ToString();
                AssertEqual(175000, payload.Length, "Payload length should be 175000.");

                CombatSyncPacket[] packets = CombatSyncProtocol.SplitIntoPackets(
                    CombatSyncProtocol.PacketSnapshot, 99L, 777, payload);
                AssertEqual(5, packets.Length, "175 KB payload with 40 KB chunks must split into 5 packets.");
                for (int i = 0; i < packets.Length; i++)
                {
                    AssertEqual(8, packets[i].protocol, "Packet protocol version must be 8.");
                    AssertEqual((short)i, packets[i].chunkIndex, "chunkIndex mismatch.");
                    AssertEqual((short)5, packets[i].chunkCount, "chunkCount mismatch.");
                    AssertTrue(packets[i].data.Length <= 40000, "Chunk exceeded 40,000 chars.");
                }
                AssertEqual(15000, packets[4].data.Length, "Last chunk length should be 15,000.");

                // Reassemble out-of-order with a duplicate chunk in the middle
                SyncChunkReassembler reassembler = new SyncChunkReassembler();
                string complete;
                AssertFalse(reassembler.TryAccept(packets[3], 10f, out complete), "Chunk 3 alone must not complete.");
                AssertFalse(reassembler.TryAccept(packets[1], 10.5f, out complete), "Chunk 1 must not complete.");
                AssertFalse(reassembler.TryAccept(packets[4], 11f, out complete), "Chunk 4 must not complete.");
                AssertFalse(reassembler.TryAccept(packets[1], 11.2f, out complete), "Duplicate chunk 1 must be ignored (not over-count).");
                AssertFalse(reassembler.TryAccept(packets[0], 11.5f, out complete), "4 unique chunks must not complete yet.");
                AssertTrue(reassembler.TryAccept(packets[2], 12f, out complete), "Final chunk 2 must complete reassembly.");
                AssertEqual(payload, complete, "Reassembled 175 KB payload does not match original.");

                // Timeout pruning test (> 12s between chunks invalidates stale pending transfer)
                CombatSyncPacket t0 = new CombatSyncPacket
                {
                    protocol = 8,
                    kind = CombatSyncProtocol.PacketSnapshot,
                    sequence = 100L,
                    transferId = 888,
                    chunkIndex = 0,
                    chunkCount = 2,
                    data = "PART_ZERO",
                };
                CombatSyncPacket t1 = new CombatSyncPacket
                {
                    protocol = 8,
                    kind = CombatSyncProtocol.PacketSnapshot,
                    sequence = 100L,
                    transferId = 888,
                    chunkIndex = 1,
                    chunkCount = 2,
                    data = "PART_ONE",
                };
                AssertFalse(reassembler.TryAccept(t0, 100f, out complete), "Timeout transfer chunk 0 should stay pending.");
                // Arrive 15s later (> 12s timeout): t0 gets pruned before t1 is stored -> still incomplete!
                AssertFalse(reassembler.TryAccept(t1, 115f, out complete), "Expired transfer chunk 0 must be pruned on timeout.");

                // Conflicting metadata on same transferId throws InvalidDataException
                CombatSyncPacket conflict = new CombatSyncPacket
                {
                    protocol = 8,
                    kind = CombatSyncProtocol.PacketDelta, // mismatched kind!
                    sequence = 100L,
                    transferId = 888,
                    chunkIndex = 0,
                    chunkCount = 2,
                    data = "BAD",
                };
                AssertThrows<InvalidDataException>(delegate
                {
                    string unused;
                    reassembler.TryAccept(conflict, 116f, out unused);
                }, "Conflicting chunk metadata must throw InvalidDataException.");
            });
        }

        // =========================================================================
        // Suite 11: AutoCastController & ModConfig v9
        // =========================================================================

        private static void RunSuite11_AutoCastAndConfig()
        {
            Test("AbilityTrigger_IsCastByOwnerInputBinding", delegate
            {
                FieldInfo bindingField = typeof(AutoCastController).GetField(
                    "IsCastByOwnerInputField",
                    BindingFlags.Static | BindingFlags.NonPublic);
                AssertNotNull(bindingField, "AutoCastController.IsCastByOwnerInputField static field missing.");
                FieldInfo bound = bindingField.GetValue(null) as FieldInfo;
                AssertNotNull(bound, "AbilityTrigger._isCastByOwnerInput reflection binding resolved to null!");
                AssertEqual(typeof(bool), bound.FieldType, "_isCastByOwnerInput must be bool.");
                AssertEqual(typeof(AbilityTrigger), bound.DeclaringType, "_isCastByOwnerInput must be declared on AbilityTrigger.");

                MethodInfo helper = typeof(AutoCastController).GetMethod(
                    "IsTriggerCastByOwnerInput",
                    BindingFlags.Static | BindingFlags.NonPublic);
                AssertNotNull(helper, "AutoCastController.IsTriggerCastByOwnerInput helper missing.");

                AssertFalse((bool)helper.Invoke(null, new object[] { null }), "null trigger must return false.");

                St_E_MassCleanse trig = CreateAliveUnityMock<St_E_MassCleanse>();
                bound.SetValue(trig, false);
                AssertFalse((bool)helper.Invoke(null, new object[] { trig }), "_isCastByOwnerInput=false should return false.");
                bound.SetValue(trig, true);
                AssertTrue((bool)helper.Invoke(null, new object[] { trig }), "_isCastByOwnerInput=true should return true.");
            });

            Test("NestedScopeStack_LifoUnwindAndManualInputGuard", delegate
            {
                ModConfig cfg = new ModConfig();
                cfg.Normalize();
                cfg.EnableSkillControl = true;
                cfg.AutoCastServerOnly = false;

                AutoCastController ctrl = new AutoCastController(delegate { return cfg; }, delegate { });
                FieldInfo stackField = typeof(AutoCastController).GetField(
                    "_scopeStack",
                    BindingFlags.Static | BindingFlags.NonPublic);
                AssertNotNull(stackField, "AutoCastController._scopeStack not found.");

                try
                {
                    AssertTrue(ctrl.EnterScope("Bismuth", null), "Outer EnterScope(Bismuth) should return true.");
                    IList stack = stackField.GetValue(null) as IList;
                    AssertNotNull(stack, "_scopeStack should be initialized.");
                    AssertEqual(1, stack.Count, "Stack depth should be 1 after outer EnterScope.");

                    AssertTrue(ctrl.EnterScope("Paranoia", null), "Nested EnterScope(Paranoia) should return true.");
                    AssertEqual(2, stack.Count, "Stack depth should be 2 after nested EnterScope.");

                    // Manual cast guard inside active scope must never increment AutoCastsSeen
                    St_E_MassCleanse trig = CreateAliveUnityMock<St_E_MassCleanse>();
                    CastInfo info = new CastInfo();
                    ctrl.RewriteQueuedCast(trig, 0, ref info, true);
                    AssertEqual(0, ctrl.AutoCastsSeen, "Manual isOwnerInput=true cast must not count as auto-cast.");

                    // Unwind inner scope -> outer Bismuth must remain active!
                    ctrl.ExitScope();
                    AssertEqual(1, stack.Count, "Exiting inner scope must leave outer scope intact (depth=1).");
                    object topFrame = stack[0];
                    FieldInfo srcField = topFrame.GetType().GetField("Source", BindingFlags.Instance | BindingFlags.Public);
                    AssertEqual("Bismuth", srcField.GetValue(topFrame), "Remaining outer frame must be Bismuth.");

                    // Unwind outer scope -> depth 0; extra ExitScope must be safe no-op
                    ctrl.ExitScope();
                    AssertEqual(0, stack.Count, "Exiting outer scope must empty stack.");
                    ctrl.ExitScope();
                    AssertEqual(0, stack.Count, "Extra ExitScope on empty stack must be safe.");

                    // Disabled skill control refuses EnterScope
                    cfg.EnableSkillControl = false;
                    AssertFalse(ctrl.EnterScope("Bismuth", null), "Disabled EnableSkillControl must refuse EnterScope.");
                    AssertEqual(0, stack.Count, "Refused EnterScope must not push.");
                }
                finally
                {
                    IList s = stackField.GetValue(null) as IList;
                    if (s != null) s.Clear();
                }
            });

            Test("ModConfig_V9Migration_CleanedKeywordsAndThresholdClamping", delegate
            {
                // 1) v8 default keywords migrate cleanly to v9 cleaned list
                ModConfig v8Default = new ModConfig();
                v8Default.ConfigVersion = 8;
                v8Default.FriendlySkillKeywords =
                    "MassCleanse,Cleanse,Purify,MassProtection,Protection,Purgatory_Heal,Heal,Shield,Sanctuary,HarmlessWhispers,RepulsiveShield,Baptism,OrbOfLight";
                v8Default.SelfSkillKeywords = "MassCleanse,Cleanse,Purify";
                v8Default.HybridAllyHealThreshold = 0.25f;
                v8Default.Normalize();

                AssertEqual(12, v8Default.ConfigVersion, "ConfigVersion must migrate to 12.");
                AssertEqual(
                    "MassCleanse,Cleanse,MassProtection,Protection,Heal,Shield,Sanctuary,Baptism",
                    v8Default.FriendlySkillKeywords,
                    "v8 default FriendlySkillKeywords must migrate to cleaned v9 defaults.");
                AssertEqual("MassCleanse,Cleanse", v8Default.SelfSkillKeywords, "v8 default SelfSkillKeywords must drop Purify.");
                AssertNear(0.70, v8Default.HybridAllyHealThreshold, 1e-5, "v9 migration initializes HybridAllyHealThreshold=0.70f.");
                AssertTrue(v8Default.HudLockedClickThrough, "v9 default HudLockedClickThrough=true.");
                AssertTrue(v8Default.PinTopUpgradeOnMiniHud, "v9 default PinTopUpgradeOnMiniHud=true.");
                AssertTrue(v8Default.ConfirmF6Reset, "v9 default ConfirmF6Reset=true.");

                // 2) v8 user-customized keywords are preserved verbatim
                ModConfig v8Custom = new ModConfig();
                v8Custom.ConfigVersion = 8;
                v8Custom.FriendlySkillKeywords = "MyCustomHeal,MyShield";
                v8Custom.SelfSkillKeywords = "MySelfCleanse";
                v8Custom.Normalize();
                AssertEqual("MyCustomHeal,MyShield", v8Custom.FriendlySkillKeywords, "Custom FriendlySkillKeywords must be preserved.");
                AssertEqual("MySelfCleanse", v8Custom.SelfSkillKeywords, "Custom SelfSkillKeywords must be preserved.");

                // 3) HybridAllyHealThreshold clamping [0.10f, 0.95f] at v9
                ModConfig lowCfg = new ModConfig { ConfigVersion = 9, HybridAllyHealThreshold = -0.25f };
                lowCfg.Normalize();
                AssertNear(0.10, lowCfg.HybridAllyHealThreshold, 1e-5, "HybridAllyHealThreshold must clamp low to 0.10f.");

                ModConfig highCfg = new ModConfig { ConfigVersion = 9, HybridAllyHealThreshold = 1.75f };
                highCfg.Normalize();
                AssertNear(0.95, highCfg.HybridAllyHealThreshold, 1e-5, "HybridAllyHealThreshold must clamp high to 0.95f.");

                ModConfig midCfg = new ModConfig { ConfigVersion = 9, HybridAllyHealThreshold = 0.55f };
                midCfg.Normalize();
                AssertNear(0.55, midCfg.HybridAllyHealThreshold, 1e-5, "Valid HybridAllyHealThreshold must be preserved.");
            });
        }

        // =========================================================================
        // Suite 12: Loc, TooltipRenderer & ScopeSnapshot Immutability
        // =========================================================================

        private static void RunSuite12_LocTooltipSnapshot()
        {
            Test("Loc_All13Languages_ZhTwDistinctAndFallback_NormalizeLanguage", delegate
            {
                AssertEqual(13, Loc.SupportedLanguages.Length, "Must support all 13 official languages.");
                AssertTrue(Loc.EmbeddedKeyCount >= 250, "Embedded catalog must load (>250 keys, got " + Loc.EmbeddedKeyCount + ").");

                try
                {
                    HashSet<string> distinctBossTtk = new HashSet<string>(StringComparer.Ordinal);
                    for (int i = 0; i < Loc.SupportedLanguages.Length; i++)
                    {
                        string lang = Loc.SupportedLanguages[i];
                        Loc.SetThreadLanguage(lang);
                        AssertEqual(lang, Loc.CurrentLanguage(), "SetThreadLanguage failed for " + lang);
                        string val = Loc.T("Boss击杀耗时", "Boss TTK");
                        AssertTrue(!string.IsNullOrWhiteSpace(val), "Empty translation for " + lang);
                        distinctBossTtk.Add(val);
                    }
                    AssertTrue(distinctBossTtk.Count >= 8, "Expected localized variants across 13 languages, got " + distinctBossTtk.Count);

                    // zh-TW != zh-CN on embedded key with traditional characters
                    Loc.SetThreadLanguage("zh-CN");
                    string zhCn = Loc.T("Boss击杀耗时", "Boss TTK");
                    Loc.SetThreadLanguage("zh-TW");
                    string zhTw = Loc.T("Boss击杀耗时", "Boss TTK");
                    AssertFalse(string.Equals(zhCn, zhTw, StringComparison.Ordinal), "zh-TW must differ from zh-CN (" + zhCn + " vs " + zhTw + ").");

                    // zh-TW fallback to zh (NOT en!) when key is absent from embedded catalog
                    Loc.SetThreadLanguage("zh-TW");
                    string fbTw = Loc.T("未收录繁体回退测试", "Uncataloged fallback test");
                    AssertEqual("未收录繁体回退测试", fbTw, "zh-TW missing catalog key must fall back to zh argument.");

                    Loc.SetThreadLanguage("ja-JP");
                    string fbJa = Loc.T("未收录繁体回退测试", "Uncataloged fallback test");
                    AssertEqual("Uncataloged fallback test", fbJa, "Non-Chinese missing catalog key must fall back to en argument.");

                    // NormalizeLanguage checks
                    AssertEqual("zh-CN", Loc.NormalizeLanguage("zh_cn"), "Normalize zh_cn");
                    AssertEqual("zh-CN", Loc.NormalizeLanguage("schinese"), "Normalize schinese");
                    AssertEqual("zh-CN", Loc.NormalizeLanguage("zh-SG"), "Normalize zh-SG");
                    AssertEqual("zh-TW", Loc.NormalizeLanguage("zh_tw"), "Normalize zh_tw");
                    AssertEqual("zh-TW", Loc.NormalizeLanguage("zh-HK"), "Normalize zh-HK");
                    AssertEqual("zh-TW", Loc.NormalizeLanguage("zh-Hant"), "Normalize zh-Hant");
                    AssertEqual("zh-TW", Loc.NormalizeLanguage("tchinese"), "Normalize tchinese");
                    AssertEqual("ja-JP", Loc.NormalizeLanguage("ja"), "Normalize ja");
                    AssertEqual("ko-KR", Loc.NormalizeLanguage("ko_KR"), "Normalize ko_KR");
                    AssertEqual("pt-BR", Loc.NormalizeLanguage("pt"), "Normalize pt");
                    AssertEqual("es-MX", Loc.NormalizeLanguage("es-ES"), "Normalize es-ES");
                    AssertEqual("en-US", Loc.NormalizeLanguage(""), "Normalize empty -> en-US");
                    AssertEqual("en-US", Loc.NormalizeLanguage("unknown-XX"), "Normalize unknown -> en-US");
                }
                finally
                {
                    Loc.SetThreadLanguage(null);
                }
            });

            Test("Loc_ExternalOverrides_MalformedJsonError_AndAmbiguousEnGuard", delegate
            {
                string tmp = CreateTempDir("loc");
                string locDir = Path.Combine(tmp, "Localization");
                Directory.CreateDirectory(locDir);
                try
                {
                    // "Boss TTK" is unambiguous in catalog.json; "DPS" is ambiguous ("DPS\u001fDPS" vs "均秒伤\u001fDPS").
                    string validJson = "{\n"
                        + "  \"Boss TTK\": \"OVERRIDE_BOSS_TTK\",\n"
                        + "  \"DPS\": \"AMBIGUOUS_BLOCKED\",\n"
                        + "  \"均秒伤\\u001fDPS\": \"COMPOSITE_AVG_DPS\"\n"
                        + "}";
                    File.WriteAllText(Path.Combine(locDir, "en-US.json"), validJson, new UTF8Encoding(false));

                    Loc.ReloadExternalOverrides(tmp);
                    AssertTrue(string.IsNullOrEmpty(Loc.LastOverrideError), "Valid override JSON must not set LastOverrideError.");
                    AssertEqual(3, Loc.ExternalOverrideCount, "Expected 3 loaded external override entries.");

                    Loc.SetThreadLanguage("en-US");
                    AssertEqual("OVERRIDE_BOSS_TTK", Loc.T("Boss击杀耗时", "Boss TTK"), "Unambiguous plain English override should apply.");
                    AssertEqual("DPS", Loc.T("DPS", "DPS"), "Ambiguous plain English key 'DPS' MUST NOT override via plain English.");
                    AssertEqual("COMPOSITE_AVG_DPS", Loc.T("均秒伤", "DPS"), "Composite zh\\u001fen key must still override ambiguous entry.");

                    // Now add malformed JSON alongside valid en-US.json
                    File.WriteAllText(Path.Combine(locDir, "fr-FR.json"), "{ invalid json !!!", new UTF8Encoding(false));
                    Loc.ReloadExternalOverrides(tmp);
                    AssertTrue(!string.IsNullOrEmpty(Loc.LastOverrideError), "Malformed override JSON must populate LastOverrideError.");
                    AssertTrue(Loc.LastOverrideError.IndexOf("fr-FR.json", StringComparison.Ordinal) >= 0, "LastOverrideError should mention fr-FR.json.");
                    AssertEqual("OVERRIDE_BOSS_TTK", Loc.T("Boss击杀耗时", "Boss TTK"), "Valid override files must still load despite sibling error.");
                }
                finally
                {
                    Loc.SetThreadLanguage(null);
                    Loc.ReloadExternalOverrides(null);
                    SafeDeleteDir(tmp);
                }
            });

            Test("TooltipRenderer_NeutralZero_Free_GoldRoi_BurstCap_AndGroundGemAdvice", delegate
            {
                try
                {
                    Loc.SetThreadLanguage("en-US");

                    // 1) Neutral 0% uses Muted color (#9aa8ad), NOT Positive/Negative
                    ImpactReport neutralRep = new ImpactReport
                    {
                        HeaderTitle = "Upgrade Impact",
                        Mode = PredictionMode.TelemetryCalibrated,
                        SampleCount = 25,
                        WholeBuildDpsPercent = 0f,
                        CostCurrency = "Free",
                    };
                    string neutralOut = TooltipRenderer.Render(neutralRep);
                    AssertNotNull(neutralOut, "Neutral Free report rendered null.");
                    AssertTrue(neutralOut.IndexOf("<color=#9aa8ad><b>0%</b></color>", StringComparison.Ordinal) >= 0,
                        "Neutral 0% must use Muted #9aa8ad color, got: " + neutralOut);
                    AssertTrue(neutralOut.IndexOf("Free", StringComparison.Ordinal) >= 0, "Free cost badge missing.");
                    AssertTrue(neutralOut.IndexOf("%/100 dust", StringComparison.Ordinal) < 0, "Free report must not display dust ROI.");

                    // 2) Gold ROI (%/100g)
                    ImpactReport goldRep = new ImpactReport
                    {
                        HeaderTitle = "Upgrade Impact",
                        Mode = PredictionMode.TelemetryCalibrated,
                        SampleCount = 40,
                        WholeBuildDpsPercent = 13f,
                        CostCurrency = "Gold",
                        GoldCost = 200,
                        GoldRoiPercentPer100 = 6.5f,
                    };
                    string goldOut = TooltipRenderer.Render(goldRep);
                    AssertTrue(goldOut.IndexOf("+6.5%/100g", StringComparison.Ordinal) >= 0,
                        "Gold ROI should render '+6.5%/100g', got: " + goldOut);

                    // 3) Burst cap badge
                    ImpactReport burstRep = new ImpactReport
                    {
                        HeaderTitle = "Essence Impact",
                        Mode = PredictionMode.ColdStartModel,
                        IsUtilityChargeOnly = true,
                    };
                    burstRep.PrimaryMetrics.Add(MetricChange.Create("Bonus max charges", MetricKind.Number, 1f, 2f));
                    string burstOut = TooltipRenderer.Render(burstRep);
                    AssertTrue(burstOut.IndexOf("[Burst cap]", StringComparison.Ordinal) >= 0,
                        "Burst-charge-only report must render [Burst cap], got: " + burstOut);

                    // 4) GroundGemAdvice with Duplicate Merge + Shop Gold + Dismantle comparison
                    GroundGemAdvice advice = new GroundGemAdvice
                    {
                        GemDisplayName = "Sulfur",
                        IsCalibrated = true,
                        HasDuplicateEquipped = true,
                        DuplicateSlot = SkillSlotIds.Q,
                        DuplicateSkillName = "Fireball",
                        DuplicateCurrentQuality = 100,
                        MergedQuality = 200,
                        MergeBuildDpsPercent = 14.2f,
                        ShopGoldCost = 250,
                        ShopGoldRoiPer100 = 5.7f,
                        DismantleDustAmount = 120,
                        BestUpgradeWithDismantleName = "Meteor",
                        DismantleEquivalentBuildDpsPercent = 9.1f,
                    };
                    string advOut = TooltipRenderer.RenderGroundGemAdvice(advice);
                    AssertNotNull(advOut, "RenderGroundGemAdvice returned null.");
                    AssertTrue(advOut.IndexOf("Merge Upgrade", StringComparison.Ordinal) >= 0, "Missing Merge Upgrade header.");
                    AssertTrue(advOut.IndexOf("Q · Fireball", StringComparison.Ordinal) >= 0, "Missing duplicate slot/skill.");
                    AssertTrue(advOut.IndexOf("Q100", StringComparison.Ordinal) >= 0 && advOut.IndexOf("Q200", StringComparison.Ordinal) >= 0, "Missing Q100->Q200 merge quality.");
                    AssertTrue(advOut.IndexOf("+14.2%", StringComparison.Ordinal) >= 0, "Missing +14.2% merge DPS.");
                    AssertTrue(advOut.IndexOf("Shop 250g · +5.7%/100g", StringComparison.Ordinal) >= 0, "Missing Shop Gold ROI line.");
                    AssertTrue(advOut.IndexOf("Dismantle +120 dust", StringComparison.Ordinal) >= 0, "Missing Dismantle dust line.");
                    AssertTrue(advOut.IndexOf("+9.1%", StringComparison.Ordinal) >= 0 && advOut.IndexOf("Meteor", StringComparison.Ordinal) >= 0, "Missing Dismantle equivalent comparison.");
                }
                finally
                {
                    Loc.SetThreadLanguage(null);
                }
            });

            Test("ScopeSnapshot_DeepCloneImmutability", delegate
            {
                ModConfig cfg = new ModConfig();
                cfg.Normalize();
                CombatLedger ledger = new CombatLedger(delegate { return cfg; });

                TelemetryDamageEvent dmg = MakeDamageEvent("steam:1", SkillSlotIds.Q, "St_Q", 500f, 10f);
                dmg.Steps.Add(MakeStep("gem:Gem_C_Sulfur@slot:0", 1f, 0f, 1.5f, 1f));
                dmg.EntryOriginalAmount = 333.333f;
                dmg.PreDefenseDamage = 500f;
                ledger.RecordDamage(dmg);

                TelemetryHealEvent heal = new TelemetryHealEvent
                {
                    GameTime = 10.5f,
                    Source = dmg.Source,
                    TargetPlayerKey = "steam:1",
                    TargetPlayerName = "Hero1",
                    HealerIsPlayer = true,
                    TargetIsPlayer = true,
                    IsSelfHeal = true,
                    EffectiveAmount = 200f,
                };
                ledger.RecordHeal(heal);

                ScopeSnapshot snap1 = ledger.CreateSnapshot(ScopeKeys.Run);
                AssertEqual(1, snap1.Damage.Count, "Snapshot should contain 1 damage row.");
                AssertEqual(1, snap1.Slots.Count, "Snapshot should contain 1 slot row.");
                AssertEqual(1, snap1.Modifiers.Count, "Snapshot should contain 1 modifier row.");
                AssertEqual(1, snap1.Support.Count, "Snapshot should contain 1 support row.");

                // Aggressively mutate snap1 in place
                snap1.Summary.EffectiveDamage = 999999f;
                snap1.Damage[0].EffectiveDamage = 999999f;
                snap1.Slots[0].DirectDamage = 999999f;
                snap1.Modifiers[0].CounterfactualDelta = 999999f;
                snap1.Support[0].EffectiveHeal = 999999f;
                snap1.TimelineBuckets[29] = 999999f;

                // Fresh snapshot from ledger must be completely unaffected
                ScopeSnapshot snap2 = ledger.CreateSnapshot(ScopeKeys.Run);
                AssertNear(500.0, snap2.Summary.EffectiveDamage, 1e-2, "Mutating snap1.Summary leaked into CombatLedger!");
                AssertNear(500.0, snap2.Damage[0].EffectiveDamage, 1e-2, "Mutating snap1.Damage leaked into CombatLedger!");
                AssertNear(500.0, snap2.Slots[0].DirectDamage, 1e-2, "Mutating snap1.Slots leaked into CombatLedger!");
                AssertTrue(snap2.Modifiers[0].CounterfactualDelta < 1000f, "Mutating snap1.Modifiers leaked into CombatLedger!");
                AssertNear(200.0, snap2.Support[0].EffectiveHeal, 1e-2, "Mutating snap1.Support leaked into CombatLedger!");

                // Reverse direction: recording more damage must NOT mutate snap2
                ledger.RecordDamage(MakeDamageEvent("steam:1", SkillSlotIds.Q, "St_Q", 300f, 11f));
                AssertNear(500.0, snap2.Summary.EffectiveDamage, 1e-2, "Later ledger writes leaked into snap2.Summary!");
                AssertNear(500.0, snap2.Damage[0].EffectiveDamage, 1e-2, "Later ledger writes leaked into snap2.Damage!");

                // Restore isolation: restoring snap2 then mutating snap2 must NOT affect ledger
                ledger.RestoreRunSnapshot(snap2);
                snap2.Damage[0].EffectiveDamage = 777777f;
                ScopeSnapshot snap3 = ledger.CreateSnapshot(ScopeKeys.Run);
                AssertNear(500.0, snap3.Damage[0].EffectiveDamage, 1e-2, "Mutating restored snapshot leaked into CombatLedger!");
            });
        }

        // =========================================================================
        // Suite 13: Live-QA Regressions (Monster Taken, Incoming Mitigation, Non-CJK)
        // =========================================================================

        private static void RunSuite13_LiveQaRegressions()
        {
            Test("MonsterAttackResolution_RejectsBasicAttackAndFormatsCleanly", delegate
            {
                try
                {
                    Loc.SetThreadLanguage("en-US");
                    IdentityResolver.ClearCaches();

                    // 1) Hero basic attacks (projectile & melee) MUST stay classified as Basic Attack slot 100
                    Hero_Nachia nachia = CreateAliveUnityMock<Hero_Nachia>();
                    At_Atk_NachiaStaff atNachia = CreateAliveUnityMock<At_Atk_NachiaStaff>();
                    Ai_Atk_NachiaStaff aiNachia = CreateAliveUnityMock<Ai_Atk_NachiaStaff>();
                    SetField(atNachia, "_parentActor", nachia);
                    SetField(aiNachia, "_parentActor", atNachia);

                    AssertTrue(IdentityResolver.IsBasicAttackActor(aiNachia), "Hero Nachia basic attack projectile must match IsBasicAttackActor.");
                    SourceIdentity heroId = IdentityResolver.Resolve(aiNachia, default(ReactionChain), false, null);
                    AssertEqual("builtin:basic_attack", heroId.SkillKey, "Hero basic attack SkillKey mismatch.");
                    AssertEqual(SkillSlotIds.BasicAttack, heroId.SkillSlot, "Hero basic attack SkillSlot must be 100.");
                    AssertEqual(SkillSlotIds.BasicAttack, heroId.RootSkillSlot, "Hero basic attack RootSkillSlot must be 100.");

                    Hero_Aurena aurena = CreateAliveUnityMock<Hero_Aurena>();
                    Ai_Atk_AurenaSwipe aiAurena = CreateAliveUnityMock<Ai_Atk_AurenaSwipe>();
                    SetField(aiAurena, "_parentActor", aurena);
                    AssertTrue(IdentityResolver.IsBasicAttackActor(aiAurena), "Hero Aurena MeleeAttackInstance must match IsBasicAttackActor.");

                    // 2) Enemy Monster melee AttackTrigger / InstantDamageInstance must NOT be misclassified as Hero Basic Attack
                    Mon_Forest_Treant treant = CreateAliveUnityMock<Mon_Forest_Treant>();
                    At_Mon_Forest_Treant_MeleeAtk atTreant = CreateAliveUnityMock<At_Mon_Forest_Treant_MeleeAtk>();
                    Ai_Mon_Forest_Treant_MeleeAtk aiTreant = CreateAliveUnityMock<Ai_Mon_Forest_Treant_MeleeAtk>();
                    SetField(atTreant, "_parentActor", treant);
                    SetField(aiTreant, "_parentActor", atTreant);

                    AssertFalse(IdentityResolver.IsBasicAttackActor(atTreant), "Monster AttackTrigger must NOT match IsBasicAttackActor.");
                    AssertFalse(IdentityResolver.IsBasicAttackActor(aiTreant), "Monster melee attack instance must NOT match IsBasicAttackActor.");

                    SourceIdentity monMeleeId = IdentityResolver.Resolve(aiTreant, default(ReactionChain), false, nachia);
                    AssertEqual("mon_atk:Mon_Forest_Treant", monMeleeId.SkillKey, "Monster basic attack SkillKey mismatch.");
                    AssertEqual(SkillSlotIds.Unknown, monMeleeId.SkillSlot, "Monster basic attack must not use hero BasicAttack slot 100.");
                    AssertEqual("Treant · Basic attack", monMeleeId.SkillName, "Monster basic attack English display mismatch.");
                    AssertEqual(
                        "Treant · Basic attack",
                        IdentityResolver.LocalizeSupportSource(monMeleeId.SkillKey, 0, string.Empty, true, false, monMeleeId.SkillName),
                        "Support taken row must display '<Monster> · Basic attack'.");

                    // 3) Named monster ability (Ai_Mon_Forest_Treant_PowerBomb) must NEVER leak 'Mon Forest Treant Power Bomb'
                    Ai_Mon_Forest_Treant_PowerBomb powerBomb = CreateAliveUnityMock<Ai_Mon_Forest_Treant_PowerBomb>();
                    SetField(powerBomb, "_parentActor", treant);
                    AssertFalse(IdentityResolver.IsBasicAttackActor(powerBomb), "Monster PowerBomb must not match IsBasicAttackActor.");

                    SourceIdentity bombId = IdentityResolver.Resolve(powerBomb, default(ReactionChain), false, nachia);
                    AssertEqual("mon_ab:Mon_Forest_Treant|Ai_Mon_Forest_Treant_PowerBomb", bombId.SkillKey, "Monster ability SkillKey mismatch.");
                    string bombLabel = IdentityResolver.LocalizeSupportSource(bombId.SkillKey, 0, string.Empty, true, false, bombId.SkillName);
                    AssertEqual("Treant · Power Bomb", bombLabel, "Monster ability should strip 'Mon_Forest_Treant_' cleanly.");
                    AssertTrue(bombLabel.IndexOf("Mon Forest", StringComparison.OrdinalIgnoreCase) < 0, "Raw 'Mon Forest' leaked into label: " + bombLabel);

                    // 4) Direct monster entity contact + raw persisted keys + boss/noise-tail stripping
                    SourceIdentity contactId = IdentityResolver.Resolve(treant, default(ReactionChain), false, nachia);
                    AssertEqual("Mon_Forest_Treant", contactId.SkillKey, "Direct monster SkillKey mismatch.");
                    AssertEqual("Treant", contactId.SkillName, "Direct monster offline display mismatch.");

                    AssertEqual(
                        "Treant · Power Bomb",
                        IdentityResolver.LocalizeSupportSource("Ai_Mon_Forest_Treant_PowerBomb", 0, string.Empty, true, false, "Mon Forest Treant Power Bomb"),
                        "Raw legacy Ai_Mon_Forest_Treant_PowerBomb key must localize cleanly.");
                    AssertEqual(
                        "Treant · Basic attack",
                        IdentityResolver.LocalizeSupportSource("Ai_Mon_Forest_Treant_MeleeAtk", 0, string.Empty, true, false, string.Empty),
                        "Raw legacy Ai_Mon_Forest_Treant_MeleeAtk key must localize cleanly.");
                    AssertEqual(
                        "Boss Seeker · Yellow Diagram",
                        IdentityResolver.LocalizeSupportSource("Ai_Mon_DarkCave_BossSeeker_YellowDiagram_MainInstance", 0, string.Empty, true, false, string.Empty),
                        "Boss ability should strip _MainInstance boilerplate.");
                    AssertEqual(
                        "Boss White Night · Buddhas Palm",
                        IdentityResolver.LocalizeSupportSource("mon_ab:Mon_Ink_BossWhiteNight|Ai_Mon_Ink_BossWhiteNIght_BuddhasPalm_Spawner", 0, string.Empty, true, false, string.Empty),
                        "Case-mismatched game class name + _Spawner tail must strip cleanly.");

                    // 5) Self-damage formatting must remain intact in both en-US and zh-CN
                    AssertEqual(
                        "[Self] Golden Burst",
                        IdentityResolver.LocalizeSupportSource("St_Q_GoldenBurst", 0, string.Empty, true, true, "Golden Burst"),
                        "Self-damage English prefix mismatch.");

                    // 6) Verify localized zh-CN monster name ('树灵') resolves dynamically on both basic attack and named ability
                    Loc.SetThreadLanguage("zh-CN");
                    IdentityResolver.ClearCaches();
                    FieldInfo locCacheField = typeof(IdentityResolver).GetField("LocCache", BindingFlags.Static | BindingFlags.NonPublic);
                    FieldInfo locLangField = typeof(IdentityResolver).GetField("_locCacheLang", BindingFlags.Static | BindingFlags.NonPublic);
                    AssertNotNull(locCacheField, "IdentityResolver.LocCache field missing.");
                    AssertNotNull(locLangField, "IdentityResolver._locCacheLang field missing.");
                    Dictionary<string, string> locCache = (Dictionary<string, string>)locCacheField.GetValue(null);
                    locLangField.SetValue(null, "zh-CN");
                    locCache["ui:Mon_Forest_Treant"] = "树灵";

                    AssertEqual(
                        "树灵 · 普通攻击",
                        IdentityResolver.LocalizeSupportSource("mon_atk:Mon_Forest_Treant", 0, string.Empty, true, false, string.Empty),
                        "zh-CN monster melee attack must display '树灵 · 普通攻击'.");
                    AssertEqual(
                        "树灵 · Power Bomb",
                        IdentityResolver.LocalizeSupportSource("mon_ab:Mon_Forest_Treant|Ai_Mon_Forest_Treant_PowerBomb", 0, string.Empty, true, false, string.Empty),
                        "zh-CN monster ability must display '树灵 · Power Bomb' with localized monster name.");
                    AssertEqual(
                        "[自伤] 金光爆炸",
                        IdentityResolver.LocalizeSupportSource("St_Q_GoldenBurst", 0, string.Empty, true, true, "金光爆炸"),
                        "zh-CN self-damage must stay '[自伤] 金光爆炸'.");
                }
                finally
                {
                    Loc.SetThreadLanguage(null);
                    IdentityResolver.ClearCaches();
                }
            });

            Test("IncomingVsOutgoingMitigation_SupportSummaryAndRemoteDeltaSync", delegate
            {
                ModConfig cfg = new ModConfig();
                cfg.Normalize();
                CombatLedger host = new CombatLedger(delegate { return cfg; });
                host.TrackPendingDeltas = true;

                // 1) Outgoing damage with enemy armor/immunity mitigation (1200 + 300 = 1500)
                TelemetryDamageEvent outEv = MakeDamageEvent("steam:1", SkillSlotIds.Q, "St_Q_GoldenBurst", 5000f, 10f);
                outEv.ArmorPrevented = 1200f;
                outEv.ImmunityPrevented = 300f;
                host.RecordDamage(outEv);

                // 2) Incoming damage taken on player hero (mirrors v200_04_support_zhCN.png: 90 + 85 + 10 + 0 = 185 taken; 455 + 207 + 142 = 804 mitigated)
                TelemetryDamageEvent inContact = MakeDamageEvent("environment", SkillSlotIds.Unknown, "Mon_Forest_Treant", 90f, 11f);
                inContact.IsEnvironment = true;
                inContact.VictimIsPlayer = true;
                inContact.VictimPlayerKey = "steam:1";
                inContact.VictimPlayerName = "Hero1";
                host.RecordDamage(inContact);

                TelemetryDamageEvent inMelee = MakeDamageEvent("environment", SkillSlotIds.Unknown, "mon_atk:Mon_Forest_Treant", 85f, 12f);
                inMelee.IsEnvironment = true;
                inMelee.VictimIsPlayer = true;
                inMelee.VictimPlayerKey = "steam:1";
                inMelee.VictimPlayerName = "Hero1";
                inMelee.ArmorPrevented = 455f;
                host.RecordDamage(inMelee);

                TelemetryDamageEvent inSelf = MakeDamageEvent("steam:1", SkillSlotIds.Q, "St_Q_GoldenBurst", 10f, 13f);
                inSelf.IsFriendly = true;
                inSelf.IsSelfDamage = true;
                inSelf.VictimIsPlayer = true;
                inSelf.VictimPlayerKey = "steam:1";
                inSelf.VictimPlayerName = "Hero1";
                inSelf.ArmorPrevented = 207f;
                host.RecordDamage(inSelf);

                TelemetryDamageEvent inImmune = MakeDamageEvent("environment", SkillSlotIds.Unknown, "mon_ab:Mon_Forest_Treant|Ai_Mon_Forest_Treant_PowerBomb", 0f, 14f);
                inImmune.IsEnvironment = true;
                inImmune.VictimIsPlayer = true;
                inImmune.VictimPlayerKey = "steam:1";
                inImmune.VictimPlayerName = "Hero1";
                inImmune.ImmunityPrevented = 142f;
                inImmune.WasImmune = true;
                host.RecordDamage(inImmune);

                ScopeSummary hostSum = host.GetSummary(ScopeKeys.Run);
                AssertNear(1200.0, hostSum.ArmorPrevented, 1e-2, "Outgoing ArmorPrevented must remain 1200.");
                AssertNear(300.0, hostSum.ImmunityPrevented, 1e-2, "Outgoing ImmunityPrevented must remain 300.");
                AssertNear(185.0, hostSum.DamageTaken, 1e-2, "Incoming DamageTaken should be 185.");
                AssertNear(662.0, hostSum.TakenArmorPrevented, 1e-2, "Incoming TakenArmorPrevented should be 455 + 207 = 662.");
                AssertNear(142.0, hostSum.TakenImmunityPrevented, 1e-2, "Incoming TakenImmunityPrevented should be 142.");
                AssertNear(804.0, hostSum.TakenMitigated, 1e-2, "Incoming TakenMitigated should be 804 (not outgoing 1500).");

                // 3) Remote client receives Protocol v7 snapshot -> TakenMitigated derived cleanly
                CombatLedger client = new CombatLedger(delegate { return cfg; });
                string snapEncoded = CombatSyncProtocol.EncodeScopes(host.CreateAllSnapshots());
                ScopeSnapshot[] snapDecoded = CombatSyncProtocol.DecodeScopes(snapEncoded);
                host.ConsumePendingDeltas(); // flush initial deltas after full snapshot
                for (int i = 0; i < snapDecoded.Length; i++)
                {
                    client.ReplaceRemoteScope(snapDecoded[i].Summary.Scope, snapDecoded[i]);
                }

                ScopeSummary clientSum1 = client.GetSummary(ScopeKeys.Run);
                AssertNear(1200.0, clientSum1.ArmorPrevented, 1e-2, "Remote outgoing ArmorPrevented mismatch.");
                AssertNear(804.0, clientSum1.TakenMitigated, 1e-2, "Remote snapshot TakenMitigated must equal 804.");

                // 4) Remote client receives incremental delta with additional taken hit (+100 armor, +50 immunity -> 954 total)
                TelemetryDamageEvent inDelta = MakeDamageEvent("environment", SkillSlotIds.Unknown, "mon_atk:Mon_Forest_Treant", 20f, 15f);
                inDelta.IsEnvironment = true;
                inDelta.VictimIsPlayer = true;
                inDelta.VictimPlayerKey = "steam:1";
                inDelta.VictimPlayerName = "Hero1";
                inDelta.ArmorPrevented = 100f;
                inDelta.ImmunityPrevented = 50f;
                host.RecordDamage(inDelta);

                string delta1Encoded = CombatSyncProtocol.EncodeScopes(host.ConsumePendingDeltas());
                client.ApplyRemoteDeltas(CombatSyncProtocol.DecodeScopes(delta1Encoded));
                ScopeSummary clientSum2 = client.GetSummary(ScopeKeys.Run);
                AssertNear(762.0, clientSum2.TakenArmorPrevented, 1e-2, "Remote delta TakenArmorPrevented must accumulate to 762.");
                AssertNear(192.0, clientSum2.TakenImmunityPrevented, 1e-2, "Remote delta TakenImmunityPrevented must accumulate to 192.");
                AssertNear(954.0, clientSum2.TakenMitigated, 1e-2, "Remote delta TakenMitigated must accumulate to 954.");

                // 5) Remote client receives outgoing-only delta (empty Support list) -> TakenMitigated must NOT reset to 0!
                TelemetryDamageEvent outOnly = MakeDamageEvent("steam:1", SkillSlotIds.Q, "St_Q_GoldenBurst", 1000f, 16f);
                outOnly.ArmorPrevented = 250f;
                host.RecordDamage(outOnly);

                string delta2Encoded = CombatSyncProtocol.EncodeScopes(host.ConsumePendingDeltas());
                client.ApplyRemoteDeltas(CombatSyncProtocol.DecodeScopes(delta2Encoded));
                ScopeSummary clientSum3 = client.GetSummary(ScopeKeys.Run);
                AssertNear(1450.0, clientSum3.ArmorPrevented, 1e-2, "Remote outgoing ArmorPrevented should increment to 1450.");
                AssertNear(954.0, clientSum3.TakenMitigated, 1e-2, "Outgoing-only delta must preserve cumulative TakenMitigated=954.");

                // 6) Legacy v3/v4 RunPersistence snapshot (TakenArmorPrevented=0 in summary) backfills cleanly from Support rows
                ScopeSnapshot legacy = host.CreateSnapshot(ScopeKeys.Run);
                legacy.Summary.TakenArmorPrevented = 0f;
                legacy.Summary.TakenImmunityPrevented = 0f;
                CombatLedger restored = new CombatLedger(delegate { return cfg; });
                restored.RestoreRunSnapshot(legacy);
                AssertNear(954.0, restored.GetSummary(ScopeKeys.Run).TakenMitigated, 1e-2, "Legacy snapshot restore must backfill TakenMitigated=954.");
            });

            Test("UiFactory_ContainsCjkOrHangul_ClassifiesAll13OfficialLanguages", delegate
            {
                int cjkCount = 0;
                int nonCjkCount = 0;
                for (int i = 0; i < Loc.SupportedLanguages.Length; i++)
                {
                    string code = Loc.SupportedLanguages[i];
                    string label = Loc.LanguageDisplayName(code);
                    bool expectedCjk = code == "zh-CN" || code == "zh-TW" || code == "ja-JP" || code == "ko-KR";
                    bool actual = UiFactory.ContainsCjkOrHangul(label);
                    AssertEqual(expectedCjk, actual, "ContainsCjkOrHangul mismatch for " + code + " (" + label + ").");
                    if (actual) cjkCount++;
                    else nonCjkCount++;
                }
                AssertEqual(4, cjkCount, "Expected exactly 4 CJK/Hangul language labels.");
                AssertEqual(9, nonCjkCount, "Expected exactly 9 Latin/Cyrillic language labels.");
            });
        }

        // =========================================================================
        // Suite 14: Option A Theoretical Optimum (S1-S7 & A1-A3)
        // =========================================================================

        private static void RunSuite14_OptionATheoreticalOptimum()
        {
            Test("S1_PreRegisteredSlots_EliminateLateCastInflation", delegate
            {
                LoadoutEpochTracker tracker = new LoadoutEpochTracker();
                string pk = "steam:s1";

                // Pre-register Q and R at equip time (t=0) before any hit occurs.
                tracker.PreRegisterSlot(pk, SkillSlotIds.Q, "St_Q_Main");
                tracker.PreRegisterSlot(pk, SkillSlotIds.R, "St_R_Ult");
                tracker.TickPlayerForTest(pk, 0f, true);

                // Advance 95s of combat while Q deals 95,000 damage (1000 DPS) and R hasn't been cast yet.
                for (int t = 1; t <= 95; t++)
                {
                    tracker.RecordDamage(MakeDamageEvent(pk, SkillSlotIds.Q, "St_Q_Main", 1000f, t), null);
                    tracker.TickPlayerForTest(pk, t, true);
                }

                // In the last 5 seconds, Q deals +5,000 (100,000 total / 100s = 1000 DPS) and R is cast once for 20,000 dmg (200 DPS).
                for (int t = 96; t <= 100; t++)
                {
                    tracker.RecordDamage(MakeDamageEvent(pk, SkillSlotIds.Q, "St_Q_Main", 1000f, t), null);
                    if (t == 96)
                    {
                        tracker.RecordDamage(MakeDamageEvent(pk, SkillSlotIds.R, "St_R_Ult", 20000f, t), null);
                    }
                    tracker.TickPlayerForTest(pk, t, true);
                }

                List<PlayerEpochSnapshot> exportedS1 = tracker.ExportAllSnapshots();
                AssertEqual(1, exportedS1.Count, "Expected 1 exported S1 epoch.");
                PlayerEpochSnapshot snap = exportedS1[0];
                AssertNotNull(snap, "S1 snapshot must not be null.");
                AssertNear(100.0, snap.ActiveCombatSeconds, 1e-3, "ActiveCombatSeconds should be 100s.");
                AssertNear(100.0, snap.Slots[SkillSlotIds.Q].SlotActiveSeconds, 1e-3, "Q SlotActiveSeconds should be 100s.");
                AssertNear(100.0, snap.Slots[SkillSlotIds.R].SlotActiveSeconds, 1e-3, "Pre-registered R SlotActiveSeconds MUST be 100s (not 5s!).");
                AssertNear(1200.0, snap.CalibrationTotalBuildDps, 1e-2, "Total build DPS must be 1000 + 200 = 1200 (not 5000!).");

                // True R share is 200 / 1200 = 16.667%; a +30% R upgrade must yield +5.0% build DPS (not +24.0%!).
                ImpactReport rep = EmpiricalImpactSolver.SolveSkillUpgradeWithStats(
                    snap, SkillSlotIds.R, 1, 2, default(FinalStats), 20f, 20f, false, 1.30f, "R Upgrade");
                AssertNotNull(rep, "R upgrade report was null.");
                AssertNear(5.0, rep.WholeBuildDpsPercent.Value, 1e-2, "R upgrade whole-build DPS must be +5.0% (no 4.8x late-cast skew).");
            });

            Test("S2_UnifiedGemEpochKey_HybridGlobalLookupAndLegacyNormalization", delegate
            {
                AssertEqual("Gem_E_Vengeance@global", LoadoutEpochTracker.GemEpochKey("Gem_E_Vengeance", SkillSlotIds.Unknown),
                    "GemEpochKey(Unknown) must produce @global.");
                AssertEqual("Gem_E_Vengeance@slot:0", LoadoutEpochTracker.GemEpochKey("Gem_E_Vengeance", SkillSlotIds.Q),
                    "GemEpochKey(Q) must produce @slot:0.");

                // Legacy snapshot with broken "@slot:-1" key gets normalized to "@global" on restore!
                PlayerEpochSnapshot legacy = MakeSingleSlotEpoch(SkillSlotIds.Q, 10000f, 10f, 50);
                GemEpochStats brokenGlobal = new GemEpochStats();
                brokenGlobal.GemKey = "Gem_E_Vengeance@slot:-1";
                brokenGlobal.GemTypeName = "Gem_E_Vengeance";
                brokenGlobal.Slot = SkillSlotIds.Unknown;
                brokenGlobal.DirectProcDamage = 2500f;
                brokenGlobal.PostArmorDirectProcDamage = 2500f;
                brokenGlobal.ProcHits = 25;
                legacy.Gems[brokenGlobal.GemKey] = brokenGlobal;
                legacy.PostArmorGlobalPeriodicDamage = 2500f;

                LoadoutEpochTracker tracker = new LoadoutEpochTracker();
                tracker.RestoreSnapshots(new List<PlayerEpochSnapshot> { legacy }, 50f);
                List<PlayerEpochSnapshot> exportedS2 = tracker.ExportAllSnapshots();
                AssertEqual(1, exportedS2.Count, "Expected 1 exported S2 epoch.");
                PlayerEpochSnapshot restored = exportedS2[0];
                AssertTrue(restored.Gems.ContainsKey("Gem_E_Vengeance@global"), "Legacy @slot:-1 key must normalize to @global.");
                AssertFalse(restored.Gems.ContainsKey("Gem_E_Vengeance@slot:-1"), "Legacy @slot:-1 key must be removed.");

                // Solve upgrade for a hybrid gem socketed on Q with global proc telemetry:
                // Q = 1000 DPS, global Vengeance proc = 250 DPS (total = 1250 DPS). Doubling Vengeance proc (+100%) -> +250/1250 = +20% build DPS!
                GemUpgradeProfile prof = new GemUpgradeProfile();
                prof.GemKey = "Gem_E_Vengeance";
                prof.Scope = GemEffectScope.Hybrid;
                prof.CurProcValue = 100f;
                prof.NextProcValue = 200f;

                ImpactReport rep = EmpiricalImpactSolver.SolveGemUpgradeCore(
                    restored, "Gem_E_Vengeance", SkillSlotIds.Q, default(ProjectedStats), false, 1f, 1f, prof, true, "Vengeance");
                AssertNotNull(rep, "Hybrid @global gem report must not be null.");
                AssertNear(20.0, rep.WholeBuildDpsPercent.Value, 1e-2, "Hybrid global proc doubling should yield +20% build DPS.");
            });

            Test("S3_GemEpochStats_LiveScalingVector_DualFormulaAndSupersymmetryBonusHp", delegate
            {
                // 1) Charcoal-style dual formula captured in GemEpochStats:
                //    Hit A (normal): base=50, AP=0.5, extra=1.0, lvlMode=1, addedMultPerLevel=0.25
                //    Hit B (burning): base=100, AP=1.5, extra=1.2, lvlMode=1, addedMultPerLevel=0.50
                GemEpochStats g = new GemEpochStats();
                g.GemKey = "Gem_C_Charcoal@slot:0";
                g.GemTypeName = "Gem_C_Charcoal";
                g.Slot = SkillSlotIds.Q;
                g.ObservedEffectiveLevel = 101;
                g.DirectProcDamage = 10000f;
                g.PostArmorDirectProcDamage = 10000f;
                g.ProcHits = 20;

                ScalingVector svNorm = new ScalingVector { HasData = true, BaseCoeff = 50f, ApCoeff = 0.5f, ExtraMultiplier = 1.0f, LevelingMode = 1, AddedMultPerLevel = 0.25f };
                ScalingVector svFire = new ScalingVector { HasData = true, BaseCoeff = 100f, ApCoeff = 1.5f, ExtraMultiplier = 1.2f, LevelingMode = 1, AddedMultPerLevel = 0.50f };
                g.AddScaling(svNorm);
                g.AddScaling(svFire);

                FinalStats st0 = new FinalStats { abilityPower = 100f, maxHealth = 500f, maxHealthWithoutBonus = 500f };
                FinalStats st1 = new FinalStats { abilityPower = 200f, maxHealth = 500f, maxHealthWithoutBonus = 500f };

                // Exact at L=101 (s=100), AP=100:
                //   Norm = (50+50)*1*(1+25) = 2600; Fire = (100+150)*1.2*(1+50) = 15300; mean = 8950
                // Exact at L=101 (s=100), AP=200:
                //   Norm = (50+100)*1*26 = 3900; Fire = (100+300)*1.2*51 = 24480; mean = 14190
                float m0, m1;
                AssertTrue(g.TryEvaluateMeanBase(101, st0, 0f, out m0), "Gem TryEvaluateMeanBase(st0) failed.");
                AssertTrue(g.TryEvaluateMeanBase(101, st1, 0f, out m1), "Gem TryEvaluateMeanBase(st1) failed.");
                AssertNear(8950.0, m0, 1e-1, "Charcoal dual-formula mean at AP=100 mismatch.");
                AssertNear(14190.0, m1, 1e-1, "Charcoal dual-formula mean at AP=200 mismatch.");

                // 2) Global stat upgrade (e.g. Gem_L_Perfect adding +100 AP) penetrates into Charcoal's live ScalingVector!
                PlayerEpochSnapshot snap = MakeSingleSlotEpoch(SkillSlotIds.Q, 10000f, 10f, 50);
                snap.Slots[SkillSlotIds.Q].IndependentProcDamage = 10000f;
                snap.Slots[SkillSlotIds.Q].PostArmorIndependent = 10000f;
                snap.TotalBuildDamage = 20000f;
                snap.TotalBuildPostArmorDamage = 20000f;
                snap.Gems[g.GemKey] = g;

                ProjectedStats proj = new ProjectedStats { Current = st0, Next = st1, HasAnyStatChange = true };
                ImpactReport gRep = EmpiricalImpactSolver.SolveGlobalStatDelta(snap, proj, null, null, null, "Global AP");
                AssertNotNull(gRep, "Global AP report was null.");
                // Q direct has 0 scaling samples (0 gain), Charcoal proc (1000/2000 = 50% of build) grows 14190/8950 - 1 = +58.547% -> build +29.274%!
                double expectedPct = 0.5 * (14190.0 / 8950.0 - 1.0) * 100.0;
                AssertNear(expectedPct, gRep.WholeBuildDpsPercent.Value, 0.05, "Global AP must penetrate into live GemEpochStats ScalingVector.");

                // 3) Supersymmetry BonusHP > 0 preservation in SlotEpochStats.TryEvaluateMeanBase(lvl, stats, effectiveBonusHp)
                SlotEpochStats ssSlot = new SlotEpochStats();
                ssSlot.AddScaling(new ScalingVector { HasData = true, BaseCoeff = 100f, AddedHpCoeff = 0.5f, ExtraMultiplier = 1f });
                FinalStats ssStats = new FinalStats { maxHealth = 1f, maxHealthWithoutBonus = 500f };
                float hpNaive, hpExact;
                AssertTrue(ssSlot.TryEvaluateMeanBase(1, ssStats, out hpNaive), "Naive Supersymmetry eval failed.");
                AssertTrue(ssSlot.TryEvaluateMeanBase(1, ssStats, 300f, out hpExact), "Exact Supersymmetry eval failed.");
                AssertNear(100.0, hpNaive, 1e-2, "Legacy naive overload yields 100 (BonusHP=0).");
                AssertNear(250.0, hpExact, 1e-2, "S3 effectiveBonusHp overload must preserve 100 + 0.5*300 = 250 under Supersymmetry.");
            });

            Test("S4_UnbiasedVariableAmp_AndExactTalcPostArmorCounterfactual", delegate
            {
                // 1) Variable amp gem (e.g. Crucible/Omega) with theoretical CurModValue=0.5 -> NextModValue=1.0 (k=2.0),
                //    but live hits occur at mixed multipliers: 10 hits of unamped=100 at m=1.1 (post=110) and 10 hits at m=1.5 (post=150).
                //    True total affected damage = 1100 + 1500 = 2600; true unamped base = 1000 + 1000 = 2000;
                //    Exact counterfactual when amp doubles (m_new = 1 + 2*(m-1) => 1.2 and 2.0):
                //    new damage = 1200 + 2000 = 3200 => exact ΔD = +600 = (2 - 1) * (2600 - 2000) = +600 (ZERO Jensen bias!).
                PlayerEpochSnapshot snap = MakeSingleSlotEpoch(SkillSlotIds.Q, 5000f, 10f, 50);
                // Add 1000 ratio-chain damage so we also verify direct->RatioChain lift (+20% ratio-chain share)
                snap.Slots[SkillSlotIds.Q].RatioChainDamage = 1000f;
                snap.Slots[SkillSlotIds.Q].PostArmorRatioChain = 1000f;
                snap.TotalBuildDamage = 6000f;
                snap.TotalBuildPostArmorDamage = 6000f;

                GemEpochStats gs = new GemEpochStats();
                gs.GemKey = "Gem_R_Crucible@slot:0";
                gs.GemTypeName = "Gem_R_Crucible";
                gs.Slot = SkillSlotIds.Q;
                gs.AffectedHits = 20;
                gs.AffectedHitDamage = 2600f;
                gs.PostArmorAffectedHitDamage = 2600f;
                gs.PostArmorAffectedUnampedBase = 2000f;
                gs.PostArmorAffectedDirectDamage = 2600f;
                gs.PostArmorAffectedDirectUnampedBase = 2000f;
                gs.LogMultiplierSum = 10 * Math.Log(1.1) + 10 * Math.Log(1.5);
                snap.Gems[gs.GemKey] = gs;

                GemUpgradeProfile prof = new GemUpgradeProfile();
                prof.GemKey = "Gem_R_Crucible";
                prof.CurModValue = 0.50f;
                prof.NextModValue = 1.00f;

                // Direct ΔD = +60 DPS (out of 500 direct DPS = +12%); RatioChain lift = 100 * 12% = +12 DPS; total = +72 / 600 = +12.0%!
                ImpactReport ampRep = EmpiricalImpactSolver.SolveGemUpgradeCore(
                    snap, "Gem_R_Crucible", SkillSlotIds.Q, default(ProjectedStats), false, 1f, 1f, prof, true, "Crucible");
                AssertNotNull(ampRep, "Unbiased variable amp report was null.");
                AssertNear(12.0, ampRep.WholeBuildDpsPercent.Value, 1e-2, "S4 unbiased amp + RatioChain lift must be exact +12.0%.");

                // 2) Exact Talc post-armor counterfactual:
                //    orig=100, Talc flat=+100 -> 200, then 2.0x amp -> 400 (preDefense=400), enemy armor 0.75x -> 300 post-armor.
                //    Without Talc: 100 * 2.0 * 0.75 = 150 -> exact post-armor CF = 150 (1.5x larger than naive unamped 100!).
                List<ProcessorStep> steps = new List<ProcessorStep>
                {
                    MakeStep("gem:Gem_C_Talc@slot:0", 1f, 100f, 1f, 1f),
                    MakeStep("gem:Gem_E_Might@slot:0", 1f, 0f, 2f, 1f),
                };
                float cfPost = AttributionMath.ComputePostArmorStepCounterfactual(100f, 0f, 1f, 1f, 400f, 300f, steps, 0);
                AssertNear(150.0, cfPost, 1e-3, "ComputePostArmorStepCounterfactual must preserve downstream 2x amp and 0.75x armor (= 150).");

                PlayerEpochSnapshot talcSnap = MakeSingleSlotEpoch(SkillSlotIds.Q, 3000f, 10f, 10);
                GemEpochStats tgs = new GemEpochStats();
                tgs.GemKey = "Gem_C_Talc@slot:0";
                tgs.GemTypeName = "Gem_C_Talc";
                tgs.Slot = SkillSlotIds.Q;
                tgs.AffectedHits = 10;
                tgs.PostArmorFlatCounterfactualSum = 1500f; // 10 hits * 150 post-armor CF
                talcSnap.Gems[tgs.GemKey] = tgs;

                GemUpgradeProfile talcProf = new GemUpgradeProfile();
                talcProf.GemKey = "Gem_C_Talc";
                talcProf.InternalCooldownSeconds = 8f;
                talcProf.CurFlatBonus = 100f;
                talcProf.NextFlatBonus = 200f; // 2x flat -> +1500 / 3000 = +50.0% (naive unamped gave +33.3%!)

                ImpactReport talcRep = EmpiricalImpactSolver.SolveGemUpgradeCore(
                    talcSnap, "Gem_C_Talc", SkillSlotIds.Q, default(ProjectedStats), false, 1f, 1f, talcProf, true, "TalcExact");
                AssertNotNull(talcRep, "Exact Talc report was null.");
                AssertNear(50.0, talcRep.WholeBuildDpsPercent.Value, 1e-2, "S4 exact Talc must yield +50.0% (preserving 2x amp * 0.75x armor).");
            });

            Test("S5_UltraShortCdPhysicalFloor_AndFourBucketProcSeparation", delegate
            {
                // 1) Ultra-short CD 0.19s -> 0.18s bounded by Channel=0.25s + MinDelay=0.30s -> T_min = 0.55s for both -> ratio == 1.0!
                AbilityTimingConstraints tight = new AbilityTimingConstraints
                {
                    HasData = true,
                    ChannelDuration = 0.25f,
                    MinimumDelay = 0.30f,
                    PostDelay = 0.0f,
                };
                float rFloored = EmpiricalImpactSolver.ComputeEffectiveCadenceRatio(0.19f, 0.18f, tight, 50, 40f);
                AssertNear(1.0, rFloored, 1e-5, "CD below MinimumDelay floor must yield cadence ratio == 1.000.");

                // 2) Channel=0.25s, CD 0.50s -> 0.40s, ObservedCasts=80 over 100s (T_obs=1.25s, T_min0=0.75s => slack=0.50s)
                //    T_eff0 = 1.25s, T_eff1 = 0.25 + 0.40 + 0.50 = 1.15s => ratio = 1.25 / 1.15 = 1.08696 (not naive 1.25!).
                AbilityTimingConstraints chanOnly = new AbilityTimingConstraints { HasData = true, ChannelDuration = 0.25f };
                float rSlack = EmpiricalImpactSolver.ComputeEffectiveCadenceRatio(0.50f, 0.40f, chanOnly, 80, 100f);
                AssertNear(1.25 / 1.15, rSlack, 1e-4, "Physical channel + observed cast slack cadence mismatch.");

                // 3) 4-bucket separation: Direct=500, UncappedProc=200, IcdProc=200, Burn=100 (total 1000 DPS over 10s).
                //    Skill upgrade with dmgRatio=1.20 and pure CD 2.0s -> 1.6s (cdRatio=1.25):
                //    Direct scales 1.20*1.25=1.50 (+250), Uncapped scales 1.25 (+50), ICD & Burn scale 1.00 (+0) -> exact +30.0%!
                PlayerEpochSnapshot snap = MakeSingleSlotEpoch(SkillSlotIds.Q, 5000f, 10f, 50);
                SlotEpochStats qs = snap.Slots[SkillSlotIds.Q];
                qs.IndependentProcDamage = 2000f;
                qs.PostArmorIndependent = 2000f;
                qs.IcdProcDamage = 2000f;
                qs.PostArmorIcdProc = 2000f;
                qs.BurnDamage = 1000f;
                qs.PostArmorBurn = 1000f;
                snap.TotalBuildDamage = 10000f;
                snap.TotalBuildPostArmorDamage = 10000f;

                ImpactReport rep = EmpiricalImpactSolver.SolveSkillUpgradeWithStats(
                    snap, SkillSlotIds.Q, 1, 2, default(FinalStats), 0f, 2.0f, 1.6f, true, default(AbilityTimingConstraints), 1.20f, "Q4Bucket");
                AssertNotNull(rep, "4-bucket report was null.");
                AssertNear(30.0, rep.WholeBuildDpsPercent.Value, 1e-2, "ICD procs and Burn must NOT scale with slot CDR (expected exact +30.0%).");
            });

            Test("S6_DustBudgetSolver_RemainderTrap_IntraSlotSynergy_AdditiveCrossSlot_AndOuterGlobal", delegate
            {
                // 1) Remainder trap: Budget 100, Slot Q cost 60 (+100 DPS = +10%), Slot W cost 50 (+80 DPS = +8%), Slot E cost 50 (+80 DPS = +8%)
                //    Greedy takes Q (60 dust -> +10%, 40 left); Exact 2-layer DP takes W + E (100 dust -> +16.0%)!
                DustBudgetProblem trap = new DustBudgetProblem { AvailableDust = 100, BaselineTotalBuildDps = 1000f };
                DustBudgetOuterScenario sc1 = new DustBudgetOuterScenario { OuterDustCost = 0, NonSlotDps = 0f };
                sc1.SlotGroups.Add(MakeSimpleSlotGroup(SkillSlotIds.Q, 500f, "St_Q", 60, 1.20f)); // +100 DPS
                sc1.SlotGroups.Add(MakeSimpleSlotGroup(SkillSlotIds.W, 250f, "St_W", 50, 1.32f)); // +80 DPS
                sc1.SlotGroups.Add(MakeSimpleSlotGroup(SkillSlotIds.E, 250f, "St_E", 50, 1.32f)); // +80 DPS
                trap.Scenarios.Add(sc1);

                DustBudgetPlan trapPlan = DustBudgetSolver.SolveExact2LayerDp(trap);
                AssertEqual(100, trapPlan.TotalDustSpent, "Exact DP must spend full 100 dust on W+E.");
                AssertEqual(0, trapPlan.RemainingDust, "Remaining dust should be 0.");
                AssertNear(16.0, trapPlan.TotalBuildDpsPercent, 1e-2, "Exact DP must beat greedy remainder trap (+16.0% vs +10.0%).");

                // 2) Intra-slot multiplicative synergy (1.30 * 1.25 - 1 = +62.5%) & Cross-slot additive law (NOT cumFactor multiply!)
                DustBudgetProblem syn = new DustBudgetProblem { AvailableDust = 150, BaselineTotalBuildDps = 1000f };
                DustBudgetOuterScenario sc2 = new DustBudgetOuterScenario { OuterDustCost = 0, NonSlotDps = 0f };
                DustBudgetSlotGroup qGrp = MakeSimpleSlotGroup(SkillSlotIds.Q, 500f, "St_Q", 50, 1.30f);
                DustBudgetItemCurve qGem = new DustBudgetItemCurve { IsSkill = false, Slot = SkillSlotIds.Q, TypeKey = "Gem_Amp", DisplayName = "Amp" };
                qGem.States.Add(new DustBudgetItemState { Steps = 0, Value = 100, CumulativeCost = 0, DirectMult = 1f });
                qGem.States.Add(new DustBudgetItemState { Steps = 1, Value = 200, CumulativeCost = 50, DirectMult = 1.25f });
                qGrp.GemCurves.Add(qGem);
                sc2.SlotGroups.Add(qGrp); // Q upgraded with both: 500 * 1.30 * 1.25 = 812.5 (+312.5 DPS)
                sc2.SlotGroups.Add(MakeSimpleSlotGroup(SkillSlotIds.W, 500f, "St_W", 50, 1.20f)); // W upgraded: 500 * 1.20 = 600 (+100 DPS)
                syn.Scenarios.Add(sc2);

                DustBudgetPlan synPlan = DustBudgetSolver.SolveExact2LayerDp(syn);
                // Exact total DPS = 812.5 + 600 = 1412.5 => exact +41.25% (captures +37.5 intra-slot synergy, and adds +100 cross-slot without cumFactor error!)
                AssertEqual(150, synPlan.TotalDustSpent, "Must buy all 3 upgrades (150 dust).");
                AssertNear(41.25, synPlan.TotalBuildDpsPercent, 1e-2, "Exact 2-layer DP must give +41.25% (multiplicative intra-slot, additive cross-slot).");

                // 3) Outer global-stat scenario (e.g. Gem_L_Perfect boosting Q+W+BasicAttack) wins over local-only scenario!
                DustBudgetProblem outerProb = new DustBudgetProblem { AvailableDust = 100, BaselineTotalBuildDps = 1000f };
                DustBudgetOuterScenario sLocal = new DustBudgetOuterScenario { OuterDustCost = 0, NonSlotDps = 200f };
                sLocal.SlotGroups.Add(MakeSimpleSlotGroup(SkillSlotIds.Q, 400f, "St_Q", 100, 1.25f)); // local best = +100 DPS (+10%)
                sLocal.SlotGroups.Add(MakeSimpleSlotGroup(SkillSlotIds.W, 400f, "St_W", 100, 1.20f));
                outerProb.Scenarios.Add(sLocal);

                DustBudgetOuterScenario sGlobal = new DustBudgetOuterScenario { OuterDustCost = 100, NonSlotDps = 250f }; // BasicAttack +50
                sGlobal.OuterSteps.Add(new DustBudgetStep { IsSkill = false, Slot = SkillSlotIds.Q, TypeKey = "Gem_L_Perfect", DisplayName = "Perfection", FromValue = 100, ToValue = 200, DustCost = 100 });
                sGlobal.SlotGroups.Add(MakeSimpleSlotGroup(SkillSlotIds.Q, 480f, "St_Q", 100, 1.25f)); // Q +80 from global stats
                sGlobal.SlotGroups.Add(MakeSimpleSlotGroup(SkillSlotIds.W, 480f, "St_W", 100, 1.20f)); // W +80 from global stats -> total 1210 (+21%)!
                outerProb.Scenarios.Add(sGlobal);

                DustBudgetPlan outerPlan = DustBudgetSolver.SolveExact2LayerDp(outerProb);
                AssertEqual(1, outerPlan.Steps.Count, "Outer global-stat scenario should be chosen.");
                AssertEqual("Gem_L_Perfect", outerPlan.Steps[0].TypeKey, "Must pick Gem_L_Perfect outer scenario.");
                AssertNear(21.0, outerPlan.TotalBuildDpsPercent, 1e-2, "Outer global-stat scenario gain must be exact +21.0%.");
            });

            Test("S7_SocketOptimizer_PureWhite_BlossomDeconvolution_IcdCap_And3SlotCycle", delegate
            {
                // 1) Gem_L_PureWhite IL fix
                GemDescriptor pw = GemRegistry.GetDescriptor("Gem_L_PureWhite");
                AssertNotNull(pw, "Gem_L_PureWhite descriptor must exist.");
                AssertTrue(pw.IsAmountChain, "Gem_L_PureWhite MUST have IsAmountChain == true.");

                // 2) Bare-slot deconvolution: Q has Blossom (0.3x reduction -> ObservedBaseDps=300, bare=1000!), W has ObservedBaseDps=400 (bare=400).
                //    Moving Blossom Q -> W changes total DPS from 300+400=700 to 1000+120=1120 (+420 / 700 = +60.0%)!
                List<SocketSlotModel> blSlots = new List<SocketSlotModel>
                {
                    new SocketSlotModel { SlotId = SkillSlotIds.Q, SkillName = "MainQ", MaxCapacity = 2, ObservedBaseDps = 300f },
                    new SocketSlotModel { SlotId = SkillSlotIds.W, SkillName = "UtilW", MaxCapacity = 2, ObservedBaseDps = 400f },
                };
                GemUpgradeProfile blossomProf = new GemUpgradeProfile { GemKey = "Gem_E_Blossom", CurModValue = 0.70f, IsReductionMod = true };
                List<SocketGemModel> blGems = new List<SocketGemModel>
                {
                    new SocketGemModel { TypeKey = "Gem_E_Blossom", DisplayName = "Blossom", CurrentSlotIndex = 0, Profile = blossomProf },
                };
                List<SocketSwapRecommendation> blRecs = SocketOptimizer.SolveOptimalSocketsCore(blSlots, blGems, 700f);
                AssertEqual(1, blRecs.Count, "Deconvolved Blossom must yield 1 move recommendation.");
                AssertEqual(SkillSlotIds.Q, blRecs[0].FromSlot, "Blossom must move off Q.");
                AssertEqual(SkillSlotIds.W, blRecs[0].ToSlot, "Blossom must move onto W.");
                AssertNear(60.0, blRecs[0].BuildDpsGainPercent, 1e-1, "Deconvolved Blossom move must yield exact +60.0% DPS.");

                // 3) Real ICD-capped proc frequency replaces fake 1.05x heuristic:
                //    ICD=5s (max 0.2/s) on 1.0/s slot vs 5.0/s slot -> 0 gain -> 0 recommendations!
                List<SocketSlotModel> icdSlots = new List<SocketSlotModel>
                {
                    new SocketSlotModel { SlotId = SkillSlotIds.Q, SkillName = "SlowQ", MaxCapacity = 2, ObservedBaseDps = 500f, ObservedHitRate = 1.0f, ObservedCastRate = 1.0f },
                    new SocketSlotModel { SlotId = SkillSlotIds.W, SkillName = "FastW", MaxCapacity = 2, ObservedBaseDps = 500f, ObservedHitRate = 5.0f, ObservedCastRate = 5.0f },
                };
                GemUpgradeProfile icdProf = new GemUpgradeProfile { GemKey = "Gem_Test_IcdProc", CurProcValue = 500f, InternalCooldownSeconds = 5.0f };
                List<SocketGemModel> icdGems = new List<SocketGemModel>
                {
                    new SocketGemModel { TypeKey = "Gem_Test_IcdProc", DisplayName = "IcdProc", CurrentSlotIndex = 0, Profile = icdProf, ObservedProcDps = 100f, TriggersOnHit = true },
                };
                List<SocketSwapRecommendation> icdRecs = SocketOptimizer.SolveOptimalSocketsCore(icdSlots, icdGems, 1100f);
                AssertEqual(0, icdRecs.Count, "ICD-capped proc gem already saturated at 1/ICD must NOT produce fake swap.");

                //    Uncapped proc gem (ICD=0) on 0.5/s slot (100 proc DPS) vs 3.0/s slot -> moves to W for +500 proc DPS (+45.45%)!
                icdSlots[0].ObservedHitRate = 0.5f;
                icdSlots[1].ObservedHitRate = 3.0f;
                GemUpgradeProfile uncProf = new GemUpgradeProfile { GemKey = "Gem_Test_FastProc", CurProcValue = 200f, InternalCooldownSeconds = 0f };
                List<SocketGemModel> uncGems = new List<SocketGemModel>
                {
                    new SocketGemModel { TypeKey = "Gem_Test_FastProc", DisplayName = "FastProc", CurrentSlotIndex = 0, Profile = uncProf, ObservedProcDps = 100f, TriggersOnHit = true },
                };
                List<SocketSwapRecommendation> uncRecs = SocketOptimizer.SolveOptimalSocketsCore(icdSlots, uncGems, 1100f);
                AssertEqual(1, uncRecs.Count, "Uncapped proc gem must move to 6x faster slot.");
                AssertEqual(SkillSlotIds.W, uncRecs[0].ToSlot, "Uncapped proc gem must target fast slot W.");
                AssertNear(500.0 / 1100.0 * 100.0, uncRecs[0].BuildDpsGainPercent, 0.2, "Uncapped proc gain should match 6x cadence ratio.");

                // 4) Exact 3-slot elemental rotation cycle (all 3 slots full with MaxCapacity=1):
                //    Q(Cold) holds EternalFlame (Fire), W(Fire) holds Shatter (Light), E(Light) holds Bleak (Cold)
                //    -> Optimal assignment is 3-slot cycle: Bleak->Q, EternalFlame->W, Shatter->E!
                List<SocketSlotModel> cycSlots = new List<SocketSlotModel>
                {
                    new SocketSlotModel { SlotId = SkillSlotIds.Q, SkillName = "ColdQ", MaxCapacity = 1, BaseElement = GemRegistry.ElementCold, ObservedBaseDps = 1000f },
                    new SocketSlotModel { SlotId = SkillSlotIds.W, SkillName = "FireW", MaxCapacity = 1, BaseElement = GemRegistry.ElementFire, ObservedBaseDps = 1000f },
                    new SocketSlotModel { SlotId = SkillSlotIds.E, SkillName = "LightE", MaxCapacity = 1, BaseElement = GemRegistry.ElementLight, ObservedBaseDps = 1000f },
                };
                List<SocketGemModel> cycGems = new List<SocketGemModel>
                {
                    new SocketGemModel
                    {
                        TypeKey = "Gem_U_EternalFlame", DisplayName = "EternalFlame", CurrentSlotIndex = 0, ObservedUptime = 1f,
                        Profile = new GemUpgradeProfile { GemKey = "Gem_U_EternalFlame", CurModValue = 1.0f, SynergyElement = GemRegistry.ElementFire },
                    },
                    new SocketGemModel
                    {
                        TypeKey = "Gem_C_Shatter", DisplayName = "Shatter", CurrentSlotIndex = 1, ObservedUptime = 1f,
                        Profile = new GemUpgradeProfile { GemKey = "Gem_C_Shatter", CurModValue = 0.25f, LightAmpOverride = 1.0f, SynergyElement = GemRegistry.ElementLight },
                    },
                    new SocketGemModel
                    {
                        TypeKey = "Gem_R_Bleak", DisplayName = "Bleak", CurrentSlotIndex = 2, ObservedUptime = 0.25f,
                        Profile = new GemUpgradeProfile { GemKey = "Gem_R_Bleak", CurModValue = 1.0f, IsConditionalMod = true, SynergyElement = GemRegistry.ElementCold },
                    },
                };
                List<SocketSwapRecommendation> cycRecs = SocketOptimizer.SolveOptimalSocketsCore(cycSlots, cycGems, 3000f);
                AssertEqual(1, cycRecs.Count, "Scrambled 3-slot elemental layout must produce 1 exact 3-slot cycle.");
                AssertTrue(cycRecs[0].IsCycleSwap, "Recommendation must be marked IsCycleSwap == true.");
                AssertEqual(3, cycRecs[0].CycleSteps.Count, "3-slot cycle must contain exactly 3 steps.");
                AssertTrue(cycRecs[0].BuildDpsGainPercent > 40f, "3-slot elemental rotation should yield massive positive DPS gain.");
            });

            Test("A1_ElementalAmps_AndCoupledSiblingGems", delegate
            {
                // Build = 1000 DPS over 10s (Q direct = 8000, Burn = 2000; Dark-amped subset = 1300 post / 1000 base; Light-amped = 1300 / 1000).
                PlayerEpochSnapshot snap = MakeSingleSlotEpoch(SkillSlotIds.Q, 8000f, 10f, 40);
                snap.Slots[SkillSlotIds.Q].BurnDamage = 2000f;
                snap.Slots[SkillSlotIds.Q].PostArmorBurn = 2000f;
                snap.TotalBuildDamage = 10000f;
                snap.TotalBuildPostArmorDamage = 10000f;
                snap.PostArmorBurnTotal = 2000f;
                snap.DarkAmpAffectedDamage = 1300f;
                snap.DarkAmpUnampedBase = 1000f;
                snap.LightAmpAffectedDamage = 1300f;
                snap.LightAmpUnampedBase = 1000f;

                // 1) Sulfur fireEffectAmp 0.0 -> 0.5 (+50% on 200 Burn DPS = +100 DPS = +10% build DPS!)
                ProjectedStats fireProj = new ProjectedStats
                {
                    Current = new FinalStats { fireEffectAmp = 0.0f, attackSpeedMultiplier = 1f },
                    Next = new FinalStats { fireEffectAmp = 0.5f, attackSpeedMultiplier = 1f },
                    HasAnyStatChange = true,
                };
                ImpactReport fireRep = EmpiricalImpactSolver.SolveGlobalStatDelta(snap, fireProj, null, null, null, "FireAmp");
                AssertNotNull(fireRep, "FireAmp report was null.");
                AssertNear(10.0, fireRep.WholeBuildDpsPercent.Value, 1e-2, "Sulfur fireEffectAmp +0.5 on 20% Burn share must yield exact +10.0% build DPS.");

                // 2) darkEffectAmp 0.0 -> 0.05 (0.05 -> 0.10, k=2.0): ΔD = (2-1)*(1300-1000)/10 = +30 DPS (+3.0% build DPS!)
                ProjectedStats darkProj = new ProjectedStats
                {
                    Current = new FinalStats { darkEffectAmp = 0.0f, attackSpeedMultiplier = 1f },
                    Next = new FinalStats { darkEffectAmp = 0.05f, attackSpeedMultiplier = 1f },
                    HasAnyStatChange = true,
                };
                ImpactReport darkRep = EmpiricalImpactSolver.SolveGlobalStatDelta(snap, darkProj, null, null, null, "DarkAmp");
                AssertNear(3.0, darkRep.WholeBuildDpsPercent.Value, 1e-2, "darkEffectAmp unbiased estimator must yield exact +3.0%.");

                // 3) Coupled sibling gems (Might amp increase + Shock hit count jump)
                GemEpochStats mightGs = new GemEpochStats
                {
                    GemKey = "Gem_E_Might@slot:0",
                    GemTypeName = "Gem_E_Might",
                    Slot = SkillSlotIds.Q,
                    AffectedHits = 40,
                    PostArmorAffectedHitDamage = 8000f,
                    PostArmorAffectedUnampedBase = 6400f, // m = 1.25 (+25% amp)
                    PostArmorAffectedDirectDamage = 8000f,
                    PostArmorAffectedDirectUnampedBase = 6400f,
                };
                snap.Gems[mightGs.GemKey] = mightGs;

                List<CoupledGemState> coupled = new List<CoupledGemState>
                {
                    new CoupledGemState
                    {
                        GemTypeName = "Gem_E_Might",
                        BoundSlot = SkillSlotIds.Q,
                        CurAmpValue = 0.25f,
                        NextAmpValue = 0.50f, // k = 2.0 => ΔD = (2-1)*(8000-6400)/10 = +160 DPS (+16.0%!)
                        ProcCountRatio = 1f,
                        ExtraProcScaleRatio = 1f,
                    }
                };
                ProjectedStats hpProj = new ProjectedStats
                {
                    Current = new FinalStats { maxHealth = 500f, attackSpeedMultiplier = 1f },
                    Next = new FinalStats { maxHealth = 1000f, attackSpeedMultiplier = 1f },
                    HasAnyStatChange = true,
                };
                ImpactReport coupledRep = EmpiricalImpactSolver.SolveGlobalStatDelta(snap, hpProj, null, null, coupled, "CoupledMight");
                AssertNear(16.0, coupledRep.WholeBuildDpsPercent.Value, 1e-2, "Coupled Gem_E_Might must add exact +16.0% build DPS when MaxHP rises.");

                // 4) IL-verified live v1.3+ Shock hit count formula: Floor((crit + 0.1) / 0.20) + 2
                AssertEqual(2, GemCatalogAnalyzer.EstimateShockHitCount(null, 0.0f), "Shock hits at 0% crit should be 2 (v1.3+ baseHitCount=2).");
                AssertEqual(3, GemCatalogAnalyzer.EstimateShockHitCount(null, 0.20f), "Shock hits at 20% crit should be 3.");
                AssertEqual(7, GemCatalogAnalyzer.EstimateShockHitCount(null, 1.00f), "Shock hits at 100% crit should be 7.");
            });

            Test("A2_ChaosAltarMapping_AndGlobalEssenceTooltipRendering", delegate
            {
                BonusStats ad = NativeStatProjector.MapChaosRewardToBonusStats(new ChaosReward { type = ChaosRewardType.AttackDamage, quantity = 18f });
                AssertNear(18.0, ad.attackDamageFlat, 1e-4, "Chaos AttackDamage mapping mismatch.");

                BonusStats aspd = NativeStatProjector.MapChaosRewardToBonusStats(new ChaosReward { type = ChaosRewardType.AttackSpeed, quantity = 20f });
                AssertNear(20.0, aspd.attackSpeedPercentage, 1e-4, "Chaos AttackSpeed mapping mismatch.");

                BonusStats ap = NativeStatProjector.MapChaosRewardToBonusStats(new ChaosReward { type = ChaosRewardType.AbilityPower, quantity = 25f });
                AssertNear(25.0, ap.abilityPowerFlat, 1e-4, "Chaos AbilityPower mapping mismatch.");

                BonusStats haste = NativeStatProjector.MapChaosRewardToBonusStats(new ChaosReward { type = ChaosRewardType.AbilityHaste, quantity = 15f });
                AssertNear(15.0, haste.abilityHasteFlat, 1e-4, "Chaos AbilityHaste mapping mismatch.");

                BonusStats hp = NativeStatProjector.MapChaosRewardToBonusStats(new ChaosReward { type = ChaosRewardType.MaxHealth, quantity = 150f });
                AssertNear(150.0, hp.maxHealthFlat, 1e-4, "Chaos MaxHealth mapping mismatch.");

                BonusStats armor = NativeStatProjector.MapChaosRewardToBonusStats(new ChaosReward { type = ChaosRewardType.Armor, quantity = 30f });
                AssertNear(30.0, armor.armorFlat, 1e-4, "Chaos Armor mapping mismatch.");

                // RenderChaosReward compact card text
                ImpactReport chaosRep = new ImpactReport
                {
                    HeaderTitle = "Chaos Impact",
                    Mode = PredictionMode.TelemetryCalibrated,
                    WholeBuildDpsPercent = 14.5f,
                };
                chaosRep.PrimaryMetrics.Add(MetricChange.Create("Effective HP", MetricKind.Stat, 1000f, 1250f));
                chaosRep.Notes.Add("Best target: [Q] Fireball");
                string renderedChaos = TooltipRenderer.RenderChaosReward(chaosRep);
                AssertNotNull(renderedChaos, "RenderChaosReward returned null.");
                AssertTrue(renderedChaos.Contains("+14.5%"), "RenderChaosReward must show DPS %.");
                AssertTrue(renderedChaos.Contains("+25%"), "RenderChaosReward must show EHP %.");
                AssertTrue(renderedChaos.Contains("Fireball"), "RenderChaosReward must include best target note.");

                // RenderGroundGemAdvice with A2 GlobalBuildDpsPercent + ShopGoldRoiPer100
                GroundGemAdvice gAdv = new GroundGemAdvice
                {
                    GemDisplayName = "Perfection",
                    IsGlobal = true,
                    IsCalibrated = true,
                    GlobalBuildDpsPercent = 18.2f,
                    StatSummary = "+15 AD · +15 AP",
                    ShopGoldCost = 200,
                    ShopGoldRoiPer100 = 9.1f,
                    DismantleDustAmount = 80,
                };
                string renderedGlobal = TooltipRenderer.RenderGroundGemAdvice(gAdv);
                AssertNotNull(renderedGlobal, "RenderGroundGemAdvice for global gem returned null.");
                AssertTrue(renderedGlobal.Contains("+18.2%"), "Global essence tooltip must render real % DPS.");
                AssertTrue(renderedGlobal.Contains("+9.1"), "Global essence tooltip must render Shop Gold ROI.");
            });

            Test("A3_AutoCastTargetingRules_CleanseYieldAndFullHpTieBreaker", delegate
            {
                // 1) Self has debuff -> must NOT yield (-1 => cleanse self first)
                int p1 = AutoCastTargetingRules.SelectCleanseCandidateIndex(
                    true,
                    new[] { true, true },
                    new[] { true, false },
                    new[] { 0.3f, 0.2f });
                AssertEqual(-1, p1, "When self is debuffed, PreferSelfForCleanse must cleanse self first.");

                // 2) Self is clean; Ally 0 has soft debuff (HP 0.4), Ally 1 has Hard CC (HP 0.9) -> rescue Hard CC Ally 1!
                int p2 = AutoCastTargetingRules.SelectCleanseCandidateIndex(
                    false,
                    new[] { true, true },
                    new[] { false, true },
                    new[] { 0.4f, 0.9f });
                AssertEqual(1, p2, "Clean owner must yield cleanse to Hard-CC'd ally over soft-debuffed ally.");

                // 3) Both allies Hard-CC'd -> lower HP ally wins!
                int p3 = AutoCastTargetingRules.SelectCleanseCandidateIndex(
                    false,
                    new[] { true, true },
                    new[] { true, true },
                    new[] { 0.8f, 0.35f });
                AssertEqual(1, p3, "Among Hard-CC'd allies, lower HP ally must win.");

                // 4) Nobody has debuff -> returns -1 (owner fallback)
                int p4 = AutoCastTargetingRules.SelectCleanseCandidateIndex(
                    false,
                    new[] { false, false },
                    new[] { false, false },
                    new[] { 0.5f, 0.5f });
                AssertEqual(-1, p4, "When nobody is debuffed, cleanse should fall back to self.");

                // 5) Full-HP tie-breaker: unshielded ally beats shielded ally even if farther; equal shield breaks by closer distance; injured always beats full HP!
                AssertTrue(AutoCastTargetingRules.CompareFriendlyCandidates(1.0f, 0.0f, 9f, 1.0f, 0.35f, 2f, true) < 0,
                    "Full-HP tie must prefer unshielded ally over shielded ally.");
                AssertTrue(AutoCastTargetingRules.CompareFriendlyCandidates(1.0f, 0.0f, 3f, 1.0f, 0.0f, 9f, true) < 0,
                    "Full-HP + equal-shield tie must prefer closer ally.");
                AssertTrue(AutoCastTargetingRules.CompareFriendlyCandidates(0.65f, 0.50f, 15f, 1.0f, 0.0f, 1f, true) < 0,
                    "Injured ally must always beat full-HP ally when preferLowestHealth is true.");
            });
        }

        private static DustBudgetSlotGroup MakeSimpleSlotGroup(int slotId, float baseDps, string skillKey, int stepCost, float stepMult)
        {
            DustBudgetSlotGroup g = new DustBudgetSlotGroup
            {
                Slot = slotId,
                BaseDirectAndChainDps = baseDps,
                CanReceiveCdr = true,
            };
            DustBudgetItemCurve c = new DustBudgetItemCurve
            {
                IsSkill = true,
                Slot = slotId,
                TypeKey = skillKey,
                DisplayName = skillKey,
            };
            c.States.Add(new DustBudgetItemState { Steps = 0, Value = 1, CumulativeCost = 0, DirectMult = 1f });
            c.States.Add(new DustBudgetItemState { Steps = 1, Value = 2, CumulativeCost = stepCost, DirectMult = stepMult });
            g.SkillCurve = c;
            return g;
        }

        // =========================================================================
        // Suite 15: Release-Grade Audit Regressions (#15, #16, #17)
        // =========================================================================

        private sealed class TestTmpText : TMPro.TextMeshProUGUI
        {
            public override void SetVerticesDirty() { }
            public override void SetLayoutDirty() { }
        }

        private static bool StubProfilerMarkerCtorPrefix()
        {
            return false;
        }

        private static void RunSuite15_ReleaseGradeAuditRegressions()
        {
            Test("ArmorMinus100_Sanitization_AndNoTrackingArmorPreventedZero", delegate
            {
                // 1) Exact armor == -100f yields 100f/0f = +Infinity -> discardedAmount = +Infinity.
                //    TelemetryRuntime.CaptureDefense MUST sanitize PostArmorDamage & ArmorPrevented to finite values.
                FieldInfo framesField = typeof(TelemetryRuntime).GetField("_frames", BindingFlags.Static | BindingFlags.NonPublic);
                AssertNotNull(framesField, "TelemetryRuntime._frames field must exist.");
                Stack<DamageTraceFrame> prevStack = framesField.GetValue(null) as Stack<DamageTraceFrame>;
                Stack<DamageTraceFrame> testStack = new Stack<DamageTraceFrame>();
                framesField.SetValue(null, testStack);
                try
                {
                    Hero_Nachia victim = CreateAliveUnityMock<Hero_Nachia>();

                    // Case A: armor == -100f (+Infinity discardedAmount)
                    DamageTraceFrame frameInf = new DamageTraceFrame();
                    frameInf.Victim = victim;
                    testStack.Push(frameInf);

                    DamageData dmgInf = new DamageData(DamageData.SourceType.Magic, 120f, 1f);
                    FinalDamageData fdInf = default(FinalDamageData);
                    fdInf.amount = 500f;
                    fdInf.discardedAmount = float.PositiveInfinity;
                    TelemetryRuntime.CaptureDefense(dmgInf, fdInf, victim);

                    AssertTrue(frameInf.DefenseCaptured, "CaptureDefense must mark DefenseCaptured.");
                    AssertFalse(float.IsNaN(frameInf.PostArmorDamage) || float.IsInfinity(frameInf.PostArmorDamage),
                        "PostArmorDamage must remain finite on armor == -100f (+Infinity discardedAmount).");
                    AssertNear(500.0, frameInf.PostArmorDamage, 1e-3, "PostArmorDamage should clamp safely to Max(preDefense, finalAmt).");
                    AssertFalse(float.IsNaN(frameInf.ArmorPrevented) || float.IsInfinity(frameInf.ArmorPrevented),
                        "ArmorPrevented must remain finite on armor == -100f.");
                    AssertNear(0.0, frameInf.ArmorPrevented, 1e-3, "ArmorPrevented must be 0 when postArmor >= preDefense.");
                    testStack.Pop();

                    // Case B: Se_Curse_Fragility 9,999,999 NoTracking execute without IgnoreArmor -> ArmorPrevented MUST be 0!
                    DamageTraceFrame frameNoTrack = new DamageTraceFrame();
                    frameNoTrack.Victim = victim;
                    testStack.Push(frameNoTrack);

                    DamageData dmgNoTrack = new DamageData(DamageData.SourceType.Physical, 9999999f, 1f).SetAttr(DamageAttribute.NoTracking);
                    FinalDamageData fdNoTrack = default(FinalDamageData);
                    fdNoTrack.amount = 500f;
                    fdNoTrack.discardedAmount = 6666166f; // ~3.33M armor prevented if not gated
                    TelemetryRuntime.CaptureDefense(dmgNoTrack, fdNoTrack, victim);

                    AssertNear(0.0, frameNoTrack.ArmorPrevented, 1e-4, "NoTracking hit must report ArmorPrevented == 0 in CaptureDefense.");
                    testStack.Pop();
                }
                finally
                {
                    framesField.SetValue(null, prevStack);
                }

                // 2) CombatLedger.RecordDamageTaken must also enforce ArmorPrevented == 0 for NoTracking AND sanitize non-finite amounts.
                ModConfig cfg = new ModConfig();
                cfg.Normalize();
                CombatLedger ledger = new CombatLedger(delegate { return cfg; });

                TelemetryDamageEvent fragilityEv = MakeDamageEvent("environment", SkillSlotIds.Unknown, "Se_Curse_Fragility", 500f, 5f);
                fragilityEv.IsEnvironment = true;
                fragilityEv.VictimIsPlayer = true;
                fragilityEv.VictimPlayerKey = "steam:1";
                fragilityEv.VictimPlayerName = "Hero1";
                fragilityEv.Attributes = DamageAttribute.NoTracking;
                fragilityEv.ArmorPrevented = 3333333f;
                fragilityEv.OverkillDamage = float.PositiveInfinity;
                fragilityEv.PostArmorDamage = float.PositiveInfinity;
                ledger.RecordDamage(fragilityEv);

                ScopeSummary sum = ledger.GetSummary(ScopeKeys.Run);
                AssertNear(500.0, sum.DamageTaken, 1e-2, "NoTracking execute HP damage must still record for Death Recap.");
                AssertNear(0.0, sum.TakenArmorPrevented, 1e-4, "NoTracking hit must NEVER inject fake TakenArmorPrevented.");
                AssertFalse(float.IsNaN(sum.OverkillDamage) || float.IsInfinity(sum.OverkillDamage),
                    "OverkillDamage must stay finite after +Infinity event.");
                AssertNear(0.0, LoadoutEpochTracker.SanitizeNonNegative(float.PositiveInfinity), 1e-5, "SanitizeNonNegative(+Inf) must be 0.");
                AssertNear(0.0, LoadoutEpochTracker.SanitizeNonNegative(float.NaN), 1e-5, "SanitizeNonNegative(NaN) must be 0.");
            });

            Test("ScalingVector_MaxHp_GemRFrost_BilinearAndSyncV8RoundTrip", delegate
            {
                Hero_Nachia hero = CreateAliveUnityMock<Hero_Nachia>();
                EntityStatus status = CreateAliveUnityMock<EntityStatus>();
                SetField(status, "<finalStats>k__BackingField", new FinalStats { maxHealth = 1000f, maxHealthWithoutBonus = 600f });
                SetField(hero, "_Status", status);

                // 1) Gem_R_Frost MaxHP ratio scaling: baseValue = 0.05 (5% MaxHP), GemDefault (+0.01/lvl), level 101 => mult = 2.0 => 100.0 dmg at 1000 MaxHP.
                ScalingValue frostSv = MakeScaling(0.05f, 0f, 0f, LevelScaling.GemDefault);
                frostSv.scalingMultiplier = 1f;
                ScalingVector frostVec = ScalingVector.FromMaxHealthRatioScaling(frostSv, hero, 101);
                AssertTrue(frostVec.HasData, "FromMaxHealthRatioScaling must set HasData.");
                AssertNear(0.05, frostVec.MaxHpCoeff, 1e-5, "MaxHpCoeff mismatch.");
                AssertNear(100.0, frostVec.MaxHealth, 1e-3, "MaxHealth term mismatch at MaxHP=1000, L=101.");
                AssertNear(100.0, frostVec.ScaledTotal, 1e-3, "ScaledTotal mismatch.");

                // 2) Flat MaxHP ratio (e.g. Se_M_Charge knockbackDamageHpRatio)
                ScalingVector flatHpVec = ScalingVector.FromFlatMaxHealthRatio(0.10f, hero);
                AssertTrue(flatHpVec.HasData, "FromFlatMaxHealthRatio must set HasData.");
                AssertNear(0.10, flatHpVec.MaxHpCoeff, 1e-5, "Flat MaxHpCoeff mismatch.");
                AssertNear(100.0, flatHpVec.MaxHealth, 1e-3, "Flat MaxHealth term mismatch.");

                // 3) Bilinear evaluation on both SlotEpochStats and GemEpochStats
                SlotEpochStats slotStats = new SlotEpochStats { Slot = SkillSlotIds.Q, SkillKey = "St_Q_FrostTest" };
                GemEpochStats gemStats = new GemEpochStats { GemKey = "Gem_R_Frost@slot:0", GemTypeName = "Gem_R_Frost", Slot = SkillSlotIds.Q };
                slotStats.AddScaling(frostVec);
                gemStats.AddScaling(frostVec);

                AssertTrue(slotStats.SumMaxHpW > 0.0 && slotStats.SumMaxHpWL > 0.0, "SlotEpochStats must accumulate SumMaxHpW & SumMaxHpWL.");
                AssertTrue(gemStats.SumMaxHpW > 0.0 && gemStats.SumMaxHpWL > 0.0, "GemEpochStats must accumulate SumMaxHpW & SumMaxHpWL.");

                float vBase, vDoubleHp, vDoubleQ;
                AssertTrue(gemStats.TryEvaluateMeanBase(101, new FinalStats { maxHealth = 1000f }, 0f, out vBase), "TryEvaluateMeanBase failed for baseline.");
                AssertTrue(gemStats.TryEvaluateMeanBase(101, new FinalStats { maxHealth = 2000f }, 0f, out vDoubleHp), "TryEvaluateMeanBase failed for 2x MaxHP.");
                AssertTrue(gemStats.TryEvaluateMeanBase(201, new FinalStats { maxHealth = 1000f }, 0f, out vDoubleQ), "TryEvaluateMeanBase failed for Q200 (L=201).");
                AssertNear(100.0, vBase, 1e-2, "Gem_R_Frost baseline mean evaluation mismatch.");
                AssertNear(200.0, vDoubleHp, 1e-2, "Gem_R_Frost must scale 2x with 2x MaxHP.");
                AssertNear(150.0, vDoubleQ, 1e-2, "Gem_R_Frost must scale 1.5x from Q100 (mult 2.0) to Q200 (mult 3.0).");

                // 4) CombatSyncProtocol v8 round-trip preserves SumMaxHpW and SumMaxHpWL on both slots and gems!
                PlayerEpochSnapshot snap = new PlayerEpochSnapshot
                {
                    PlayerKey = "steam:frost",
                    EpochVersion = 7,
                    ActiveCombatSeconds = 12f,
                };
                snap.Slots[SkillSlotIds.Q] = slotStats;
                snap.Gems[gemStats.GemKey] = gemStats;

                string encoded = CombatSyncProtocol.EncodeEpoch(snap);
                PlayerEpochSnapshot decoded = CombatSyncProtocol.DecodeEpoch(encoded);
                AssertNotNull(decoded, "Decoded v8 epoch must not be null.");
                AssertNear(slotStats.SumMaxHpW, decoded.Slots[SkillSlotIds.Q].SumMaxHpW, 1e-6, "Slot SumMaxHpW v8 round-trip mismatch.");
                AssertNear(slotStats.SumMaxHpWL, decoded.Slots[SkillSlotIds.Q].SumMaxHpWL, 1e-6, "Slot SumMaxHpWL v8 round-trip mismatch.");
                AssertNear(gemStats.SumMaxHpW, decoded.Gems[gemStats.GemKey].SumMaxHpW, 1e-6, "Gem SumMaxHpW v8 round-trip mismatch.");
                AssertNear(gemStats.SumMaxHpWL, decoded.Gems[gemStats.GemKey].SumMaxHpWL, 1e-6, "Gem SumMaxHpWL v8 round-trip mismatch.");
            });

            Test("EpochStats_EffectiveSlotSecondsFloor_ResetSlotClearsElemental_AndGhostPurge", delegate
            {
                // 1) SlotEpochStats.EffectiveSlotSeconds >= 1.0s floor eliminates 4x-50x first-tick DPS spikes
                SlotEpochStats fresh = new SlotEpochStats { Slot = SkillSlotIds.Q, SlotActiveSeconds = 0.05f, DirectDamage = 100f, PostArmorDirect = 100f };
                AssertNear(1.0, fresh.EffectiveSlotSeconds(10f), 1e-5, "EffectiveSlotSeconds must floor tiny active seconds (0.05s) to 1.0s.");
                AssertNear(100.0, fresh.CalibrationTotalDps(10f), 1e-2, "CalibrationTotalDps must NOT spike 20x on 0.05s active slot.");

                SlotEpochStats mature = new SlotEpochStats { Slot = SkillSlotIds.Q, SlotActiveSeconds = 6.5f };
                AssertNear(6.5, mature.EffectiveSlotSeconds(10f), 1e-5, "EffectiveSlotSeconds must keep values >= 1.0s.");

                SlotEpochStats legacy = new SlotEpochStats { Slot = SkillSlotIds.Q, SlotActiveSeconds = 0f };
                AssertNear(10.0, legacy.EffectiveSlotSeconds(10f), 1e-5, "EffectiveSlotSeconds with 0s falls back to Math.Max(1f, epochSeconds).");

                // 2) ResetSlot clears DarkAmp* / LightAmp* exposures
                PlayerEpochState state = new PlayerEpochState { PlayerKey = "steam:epoch" };
                state.Slots[SkillSlotIds.Q] = new SlotEpochStats { Slot = SkillSlotIds.Q, DirectDamage = 500f, PostArmorDirect = 500f };
                state.TotalBuildDamage = 500f;
                state.TotalBuildPostArmorDamage = 500f;
                state.DarkAmpAffectedDamage = 300f;
                state.DarkAmpUnampedBase = 200f;
                state.LightAmpAffectedDamage = 400f;
                state.LightAmpUnampedBase = 250f;

                state.ResetSlot(SkillSlotIds.Q);
                AssertNear(0.0, state.DarkAmpAffectedDamage, 1e-5, "ResetSlot must clear DarkAmpAffectedDamage.");
                AssertNear(0.0, state.DarkAmpUnampedBase, 1e-5, "ResetSlot must clear DarkAmpUnampedBase.");
                AssertNear(0.0, state.LightAmpAffectedDamage, 1e-5, "ResetSlot must clear LightAmpAffectedDamage.");
                AssertNear(0.0, state.LightAmpUnampedBase, 1e-5, "ResetSlot must clear LightAmpUnampedBase.");

                // 3) Ghost purge removes unequipped @global and @slot:100 (BasicAttack) hybrid gems and subtracts their totals
                PlayerEpochState ghost = new PlayerEpochState { PlayerKey = "steam:ghost" };
                ghost.TotalBuildDamage = 1500f;
                ghost.TotalBuildPostArmorDamage = 1500f;
                ghost.GlobalPeriodicDamage = 600f;
                ghost.PostArmorGlobalPeriodicDamage = 600f;
                ghost.Slots[SkillSlotIds.BasicAttack] = new SlotEpochStats
                {
                    Slot = SkillSlotIds.BasicAttack,
                    IndependentProcDamage = 300f,
                    PostArmorIndependent = 300f,
                };
                ghost.Gems["Gem_R_Spiral@global"] = new GemEpochStats
                {
                    GemKey = "Gem_R_Spiral@global",
                    GemTypeName = "Gem_R_Spiral",
                    Slot = SkillSlotIds.Unknown,
                    DirectProcDamage = 400f,
                    PostArmorDirectProcDamage = 400f,
                };
                ghost.Gems["Gem_R_Snow@global"] = new GemEpochStats
                {
                    GemKey = "Gem_R_Snow@global",
                    GemTypeName = "Gem_R_Snow",
                    Slot = SkillSlotIds.Unknown,
                    DirectProcDamage = 200f,
                    PostArmorDirectProcDamage = 200f,
                };
                ghost.Gems["Gem_L_Embertail@slot:100"] = new GemEpochStats
                {
                    GemKey = "Gem_L_Embertail@slot:100",
                    GemTypeName = "Gem_L_Embertail",
                    Slot = SkillSlotIds.BasicAttack,
                    DirectProcDamage = 300f,
                    PostArmorDirectProcDamage = 300f,
                };

                HashSet<string> stillEquipped = new HashSet<string>(StringComparer.Ordinal) { "Gem_R_Snow" };
                bool purged = ghost.PurgeUnequippedGlobalAndBasicAttackGems(stillEquipped);
                AssertTrue(purged, "PurgeUnequippedGlobalAndBasicAttackGems must return true when stale gems exist.");
                AssertFalse(ghost.Gems.ContainsKey("Gem_R_Spiral@global"), "Unequipped @global gem Gem_R_Spiral must be purged.");
                AssertFalse(ghost.Gems.ContainsKey("Gem_L_Embertail@slot:100"), "Unequipped @slot:100 hybrid gem Gem_L_Embertail must be purged.");
                AssertTrue(ghost.Gems.ContainsKey("Gem_R_Snow@global"), "Still-equipped @global gem Gem_R_Snow must remain.");
                AssertNear(200.0, ghost.GlobalPeriodicDamage, 1e-3, "GlobalPeriodicDamage must subtract purged @global gem.");
                AssertNear(200.0, ghost.PostArmorGlobalPeriodicDamage, 1e-3, "PostArmorGlobalPeriodicDamage must subtract purged @global gem.");
                AssertNear(0.0, ghost.Slots[SkillSlotIds.BasicAttack].IndependentProcDamage, 1e-3, "BasicAttack IndependentProcDamage must subtract purged @slot:100 gem.");
                AssertNear(0.0, ghost.Slots[SkillSlotIds.BasicAttack].PostArmorIndependent, 1e-3, "BasicAttack PostArmorIndependent must subtract purged @slot:100 gem.");
                AssertNear(800.0, ghost.TotalBuildDamage, 1e-3, "TotalBuildDamage must subtract 400+300=700 purged damage.");
                AssertNear(800.0, ghost.TotalBuildPostArmorDamage, 1e-3, "TotalBuildPostArmorDamage must subtract 400+300=700 purged damage.");
            });

            Test("AttributionMath_ShieldMultFactor_AndPostArmorInvariant", delegate
            {
                // 1) Pure ShieldMultFactor = 2.0 (e.g. Se_Star_D_ShieldDamageAmp): entry=100, preDef=100, postArmor=200
                List<ProcessorStep> steps1 = new List<ProcessorStep>
                {
                    new ProcessorStep
                    {
                        SourceKey = "star:Se_Star_D_ShieldDamageAmp",
                        RawFactor = 1f,
                        AmpFactor = 1f,
                        RedFactor = 1f,
                        ShieldMultFactor = 2.0f,
                    },
                };
                StepAttribution[] out1 = new StepAttribution[1];
                AttributionMath.Compute(100f, 0f, 1f, 1f, 100f, 200f, steps1, out1);
                AssertNear(100.0, out1[0].ShapleyDelta, 1e-2, "ShieldMultFactor=2.0 must receive +100 Shapley delta (not 0).");
                AssertNear(100.0, out1[0].CounterfactualDelta, 1e-2, "ShieldMultFactor=2.0 must receive +100 Counterfactual delta.");

                // 2) Combined Amp (1.5x) + ShieldMult (2.0x): entry=100, preDef=150, postArmor=300 => Shapley efficiency sum = 200
                List<ProcessorStep> steps2 = new List<ProcessorStep>
                {
                    new ProcessorStep { SourceKey = "gem:Sulfur", RawFactor = 1f, AmpFactor = 1.5f, RedFactor = 1f, ShieldMultFactor = 0f },
                    new ProcessorStep { SourceKey = "star:ShieldAmp", RawFactor = 1f, AmpFactor = 1f, RedFactor = 1f, ShieldMultFactor = 2.0f },
                };
                StepAttribution[] out2 = new StepAttribution[2];
                AttributionMath.Compute(100f, 0f, 1f, 1f, 150f, 300f, steps2, out2);
                AssertTrue(out2[0].ShapleyDelta > 0f && out2[1].ShapleyDelta > 0f, "Both Amp and ShieldMult steps must have positive Shapley delta.");
                AssertNear(200.0, out2[0].ShapleyDelta + out2[1].ShapleyDelta, 1e-2, "Shapley efficiency must sum to exact 300 - 100 = 200.");

                // 3) CopyAndRealizeSteps realizes actual shield gain ratio when effective > rawPostArmor (PostArmor >= Effective invariant)
                MethodInfo realizeMethod = typeof(TelemetryRuntime).GetMethod("CopyAndRealizeSteps", BindingFlags.Static | BindingFlags.NonPublic);
                AssertNotNull(realizeMethod, "TelemetryRuntime.CopyAndRealizeSteps must exist.");

                List<ProcessorStep> srcPartial = new List<ProcessorStep>
                {
                    new ProcessorStep { SourceKey = "star:ShieldAmp", RawFactor = 1f, AmpFactor = 1f, RedFactor = 1f, ShieldMultFactor = 2.0f },
                };
                List<ProcessorStep> dstPartial = new List<ProcessorStep>();
                realizeMethod.Invoke(null, new object[] { srcPartial, dstPartial, 100f, 150f });
                AssertEqual(1, dstPartial.Count, "CopyAndRealizeSteps must preserve step count.");
                AssertNear(1.5, dstPartial[0].ShieldMultFactor, 1e-3, "Partial shield break (100 -> 150) must realize ShieldMultFactor = 1.5.");

                List<ProcessorStep> dstNoShield = new List<ProcessorStep>();
                realizeMethod.Invoke(null, new object[] { srcPartial, dstNoShield, 100f, 100f });
                AssertNear(0.0, dstNoShield[0].ShieldMultFactor, 1e-5, "When effective <= rawPostArmor (no shield hit), ShieldMultFactor must clear to 0.");

                // Verify PostArmor >= Effective invariant directly
                float rawPostArmor = 100f;
                float effective = 150f;
                float postArmor = Math.Max(rawPostArmor, effective);
                AssertTrue(postArmor >= effective, "PostArmor must always be >= Effective.");
            });

            Test("ModConfig_DefaultGemStep50_AndMultiStepDustCostSumming", delegate
            {
                // 1) ModConfig default AdvisorGemQualityStep == 50 (matching native Well +50% click)
                ModConfig fresh = new ModConfig();
                AssertEqual(50, fresh.AdvisorGemQualityStep, "ModConfig default AdvisorGemQualityStep must be 50.");
                fresh.Normalize();
                AssertEqual(50, fresh.AdvisorGemQualityStep, "Normalized default AdvisorGemQualityStep must stay 50.");

                ModConfig step100 = new ModConfig { AdvisorGemQualityStep = 100 };
                step100.Normalize();
                AssertEqual(100, step100.AdvisorGemQualityStep, "Explicit +100% toggle must normalize to 100.");

                // 2) Multi-step Well dust cost summing: +100% == 2 clicks (cost(q) + cost(q+50))
                GameManager gm = CreateAliveUnityMock<GameManager>();
                DewGameplayExperienceSettings ges = CreateAliveUnityMock<DewGameplayExperienceSettings>();
                ges.gemAddedQualityOnUpgrade = 50;
                ges.gemUpgradeDreamDustByQuality = (Formula)"35 + 0.1 * x";
                ges.skillUpgradeDreamDustByLevel = (Formula)"20 + 15 * x";
                gm.ges = ges;

                int gemCost50a = PredictionEngine.ComputeMultiStepGemDustCost(gm, 100, 150); // 35 + 10 = 45
                int gemCost50b = PredictionEngine.ComputeMultiStepGemDustCost(gm, 150, 200); // 35 + 15 = 50
                int gemCost100 = PredictionEngine.ComputeMultiStepGemDustCost(gm, 100, 200); // 45 + 50 = 95
                AssertEqual(45, gemCost50a, "Single +50% Well click at Q100 must cost 45 dust.");
                AssertEqual(50, gemCost50b, "Single +50% Well click at Q150 must cost 50 dust.");
                AssertEqual(gemCost50a + gemCost50b, gemCost100, "+100% upgrade cost MUST equal exact sum of 2 native +50% clicks (95).");

                int skillCost1 = PredictionEngine.ComputeMultiStepSkillDustCost(gm, 1, 2); // 35
                int skillCost2 = PredictionEngine.ComputeMultiStepSkillDustCost(gm, 2, 3); // 50
                int skillCost1to3 = PredictionEngine.ComputeMultiStepSkillDustCost(gm, 1, 3); // 85
                AssertEqual(35, skillCost1, "Skill Lv1->2 dust cost mismatch.");
                AssertEqual(50, skillCost2, "Skill Lv2->3 dust cost mismatch.");
                AssertEqual(skillCost1 + skillCost2, skillCost1to3, "Multi-step skill dust cost Lv1->3 must equal exact sum (85).");
            });

            Test("GemRegistry_AuditInvariants_All12NewIcdsAndFlags", delegate
            {
                // All 12+ newly added/corrected ICDs from #5 & #8
                AssertNear(20.0, GemRegistry.GetDescriptor("Gem_L_SolarEye").InternalCooldownSeconds, 1e-4, "Gem_L_SolarEye ICD must be 20s.");
                AssertNear(15.0, GemRegistry.GetDescriptor("Gem_U_LastStarlight").InternalCooldownSeconds, 1e-4, "Gem_U_LastStarlight ICD must be 15s.");
                AssertNear(15.0, GemRegistry.GetDescriptor("Gem_R_Rejuvenation").InternalCooldownSeconds, 1e-4, "Gem_R_Rejuvenation ICD must be 15s.");
                AssertNear(10.0, GemRegistry.GetDescriptor("Gem_L_PureWhite").InternalCooldownSeconds, 1e-4, "Gem_L_PureWhite ICD must be 10s.");
                AssertNear(8.0, GemRegistry.GetDescriptor("Gem_C_Responsibility").InternalCooldownSeconds, 1e-4, "Gem_C_Responsibility ICD must be 8s.");
                AssertNear(8.0, GemRegistry.GetDescriptor("Gem_R_Celestial").InternalCooldownSeconds, 1e-4, "Gem_R_Celestial ICD must be 8s.");
                AssertNear(8.0, GemRegistry.GetDescriptor("Gem_E_Opportunity").InternalCooldownSeconds, 1e-4, "Gem_E_Opportunity ICD must be 8s.");
                AssertNear(5.0, GemRegistry.GetDescriptor("Gem_R_Stillness").InternalCooldownSeconds, 1e-4, "Gem_R_Stillness ICD must be 5s.");
                AssertNear(5.0, GemRegistry.GetDescriptor("Gem_E_Protection").InternalCooldownSeconds, 1e-4, "Gem_E_Protection ICD must be 5s.");
                AssertNear(4.0, GemRegistry.GetDescriptor("Gem_R_Lava").InternalCooldownSeconds, 1e-4, "Gem_R_Lava ICD must be 4s.");
                AssertNear(4.0, GemRegistry.GetDescriptor("Gem_R_Purity").InternalCooldownSeconds, 1e-4, "Gem_R_Purity ICD must be 4s.");
                AssertNear(3.0, GemRegistry.GetDescriptor("Gem_E_Insight").InternalCooldownSeconds, 1e-4, "Gem_E_Insight ICD must be 3s.");
                AssertNear(0.4, GemRegistry.GetDescriptor("Gem_E_Reflex").InternalCooldownSeconds, 1e-4, "Gem_E_Reflex ICD must be 0.4s.");

                // SolarEye: Hybrid, 20s ICD, NO totalStack count squaring
                GemDescriptor solar = GemRegistry.GetDescriptor("Gem_L_SolarEye");
                AssertEqual(GemEffectScope.Hybrid, solar.Scope, "Gem_L_SolarEye must be Hybrid.");
                AssertNull(solar.ProcCountFieldOnGem, "Gem_L_SolarEye must NOT set ProcCountFieldOnGem='totalStack'.");
                AssertTrue(solar.TriggersOnCast, "Gem_L_SolarEye must set TriggersOnCast.");

                // Apathy: Hybrid + IsGlobalModifier
                GemDescriptor apathy = GemRegistry.GetDescriptor("Gem_E_Apathy");
                AssertEqual(GemEffectScope.Hybrid, apathy.Scope, "Gem_E_Apathy must be Hybrid.");
                AssertTrue(apathy.IsGlobalModifier, "Gem_E_Apathy must have IsGlobalModifier == true.");

                // GlacialCore: HealOnlyInternalCooldown -> EffectiveDamageIcdSeconds == 0
                GemDescriptor glacial = GemRegistry.GetDescriptor("Gem_U_GlacialCore");
                AssertTrue(glacial.HealOnlyInternalCooldown, "Gem_U_GlacialCore must set HealOnlyInternalCooldown.");
                AssertNear(5.0, glacial.InternalCooldownSeconds, 1e-4, "Gem_U_GlacialCore heal ICD must remain 5s.");
                GemUpgradeProfile glacialProf = new GemUpgradeProfile
                {
                    GemKey = "Gem_U_GlacialCore",
                    InternalCooldownSeconds = glacial.InternalCooldownSeconds,
                    HealOnlyInternalCooldown = glacial.HealOnlyInternalCooldown,
                };
                AssertNear(0.0, glacialProf.EffectiveDamageIcdSeconds, 1e-5, "GlacialCore EffectiveDamageIcdSeconds must be 0.");

                // Fever Fire, PureWhite Light/10s
                AssertEqual(GemRegistry.ElementFire, GemRegistry.GetDescriptor("Gem_E_Fever").SynergyElement, "Gem_E_Fever must have SynergyElement == ElementFire.");
                GemDescriptor pw = GemRegistry.GetDescriptor("Gem_L_PureWhite");
                AssertEqual(GemRegistry.ElementLight, pw.SynergyElement, "Gem_L_PureWhite must have SynergyElement == ElementLight.");
                AssertTrue(pw.IsAmountChain, "Gem_L_PureWhite must keep IsAmountChain == true.");

                // Epiphany: RequiresCdr + UltimateOnlyCdr + FlatRefundOnEvent formula works
                GemDescriptor epiphany = GemRegistry.GetDescriptor("Gem_R_Epiphany");
                AssertTrue(epiphany.RequiresCdr, "Gem_R_Epiphany must set RequiresCdr == true.");
                AssertEqual(GemCooldownKind.FlatRefundOnEvent, epiphany.CooldownKind, "Gem_R_Epiphany must keep CooldownKind == FlatRefundOnEvent.");
                Gem_R_Epiphany epiGem = CreateAliveUnityMock<Gem_R_Epiphany>();
                ScalingValue epiRefund = MakeScaling(0.5f, 0f, 0f, LevelScaling.GemDefault);
                epiRefund.scalingMultiplier = 1f;
                epiGem.refundAmount = epiRefund;
                GemUpgradeProfile epiProf = GemCatalogAnalyzer.Analyze(
                    epiGem, 100, 200, new FinalStats(), new FinalStats(), 0f, 0f, null, null);
                AssertTrue(epiProf.UltimateOnlyCdr, "Gem_R_Epiphany profile must set UltimateOnlyCdr == true.");
                AssertTrue(epiProf.OldCdFactor.HasValue && epiProf.NewCdFactor.HasValue, "Gem_R_Epiphany FlatRefundOnEvent must populate OldCdFactor/NewCdFactor.");
                AssertNear(0.5, epiProf.OldCdFactor.Value, 1e-3, "Epiphany OldCdFactor at Q100 (r=1.0) must be 1/(1+1) = 0.5.");
                AssertNear(0.4, epiProf.NewCdFactor.Value, 1e-3, "Epiphany NewCdFactor at Q200 (r=1.5) must be 1/(1+1.5) = 0.4.");

                // Opportunity: NO bound-slot CDR
                GemDescriptor opp = GemRegistry.GetDescriptor("Gem_E_Opportunity");
                AssertEqual(GemCooldownKind.None, opp.CooldownKind, "Gem_E_Opportunity must NOT have bound-slot CooldownKind.");
                AssertEqual("reductionAmount", opp.BuffField, "Gem_E_Opportunity BuffField must be 'reductionAmount'.");

                // Adventure: goldAmount; Abyss: ScalesWithAbyssChance
                AssertEqual("goldAmount", GemRegistry.GetDescriptor("Gem_R_Adventure").BuffField, "Gem_R_Adventure BuffField must be 'goldAmount'.");
                AssertTrue(GemRegistry.GetDescriptor("Gem_R_Abyss").ScalesWithAbyssChance, "Gem_R_Abyss must set ScalesWithAbyssChance == true.");
            });

            Test("StatProjection_BonusHpDelta_RichTextNeighbor_AndColdStartDirectDamage", delegate
            {
                // 1) NativeStatProjector.GetEffectiveBonusHealth: normal projected HP delta (NO stale status.bonusStats leak!)
                EntityStatus normalStatus = CreateAliveUnityMock<EntityStatus>();
                SetField(normalStatus, "<finalStats>k__BackingField", new FinalStats { maxHealth = 600f, maxHealthWithoutBonus = 500f });
                normalStatus.bonusStats = new BonusStats { maxHealthFlat = 100f };

                FinalStats projectedNormal = new FinalStats { maxHealth = 800f, maxHealthWithoutBonus = 500f };
                float bonus2Arg = NativeStatProjector.GetEffectiveBonusHealth(normalStatus, projectedNormal);
                AssertNear(300.0, bonus2Arg, 1e-3, "Normal projected GetEffectiveBonusHealth (2-arg) must reflect +200 flat HP delta (300, not stale 100).");

                float bonus3Arg = NativeStatProjector.GetEffectiveBonusHealth(
                    normalStatus, projectedNormal, new BonusStats { maxHealthFlat = 200f });
                AssertNear(300.0, bonus3Arg, 1e-3, "Normal projected GetEffectiveBonusHealth (3-arg) must equal 300.");

                // 2) Supersymmetry (maxHealth == 1) projected flat HP delta via 3-arg overload
                EntityStatus superStatus = CreateAliveUnityMock<EntityStatus>();
                SetField(superStatus, "<finalStats>k__BackingField", new FinalStats { maxHealth = 1f, maxHealthWithoutBonus = 500f });
                superStatus.bonusStats = new BonusStats { maxHealthFlat = 100f };

                float superBonus = NativeStatProjector.GetEffectiveBonusHealth(
                    superStatus,
                    new FinalStats { maxHealth = 1f, maxHealthWithoutBonus = 500f },
                    new BonusStats { maxHealthFlat = 250f });
                AssertNear(350.0, superBonus, 1e-3, "Supersymmetry (maxHealth==1) projected GetEffectiveBonusHealth must include extraDelta (100 + 250 = 350).");

                // 3) BuildNeighborText strips rich-text tags BEFORE slicing to 24 chars
                AssertEqual("Fire damage", NativeExpressionEvaluator.StripRichTextTags("<color=yellow>Fire</color> <color=#ff8800>damage</color>"),
                    "StripRichTextTags must strip TMP color tags cleanly.");
                MethodInfo neighborMethod = typeof(NativeExpressionEvaluator).GetMethod("BuildNeighborText", BindingFlags.Static | BindingFlags.NonPublic);
                AssertNotNull(neighborMethod, "NativeExpressionEvaluator.BuildNeighborText must exist.");
                List<DewInternal.LocaleNode> nodes = new List<DewInternal.LocaleNode>
                {
                    new DewInternal.LocaleNode { type = DewInternal.LocaleNodeType.Text, textData = "Deals <color=#ffaa00>" },
                    new DewInternal.LocaleNode { type = DewInternal.LocaleNodeType.Expression },
                    new DewInternal.LocaleNode { type = DewInternal.LocaleNodeType.Text, textData = "</color> <color=#ff5500>Fire damage</color> to foes" },
                };
                string neighbor = (string)neighborMethod.Invoke(null, new object[] { nodes, 1 });
                AssertTrue(neighbor.IndexOf("damage", StringComparison.OrdinalIgnoreCase) >= 0,
                    "BuildNeighborText must strip rich-text before slicing so 'damage' is preserved (got: " + neighbor + ").");

                // 4) ColdStartSolver.FindDirectDamageExpressions: centerDamageAmp composite included; shield/heal/duration/stat-bonus excluded
                List<EvaluatedDescExpr> descExprs = new List<EvaluatedDescExpr>
                {
                    new EvaluatedDescExpr { Raw = "(1+centerDamageAmp)*dmgFactor", ContextText = "Deals damage", Current = 300f, Next = 360f },
                    new EvaluatedDescExpr { Raw = "centerDamageAmp", ContextText = "Deals damage", Current = 0.5f, Next = 0.6f },
                    new EvaluatedDescExpr { Raw = "perHitShield", ContextText = "Deals damage and grants shield", Current = 80f, Next = 100f },
                    new EvaluatedDescExpr { Raw = "healAmount", ContextText = "Deals damage and heals", Current = 60f, Next = 75f },
                    new EvaluatedDescExpr { Raw = "duration", ContextText = "Deals damage over seconds", Current = 4f, Next = 5f },
                    new EvaluatedDescExpr { Raw = "attackDamageBonus", ContextText = "Grants attack damage", Current = 20f, Next = 25f },
                    new EvaluatedDescExpr { Raw = "adBonusDmg", ContextText = "Deals bonus damage", Current = 50f, Next = 65f },
                };
                List<EvaluatedDescExpr> filtered = ColdStartSolver.FindDirectDamageExpressions(descExprs);
                AssertEqual(2, filtered.Count, "FindDirectDamageExpressions must keep only composite centerDamageAmp*dmgFactor and adBonusDmg.");
                AssertEqual("(1+centerDamageAmp)*dmgFactor", filtered[0].Raw, "Composite centerDamageAmp*dmgFactor must be included.");
                AssertEqual("adBonusDmg", filtered[1].Raw, "Genuine bonus-damage hit adBonusDmg must be included.");

                // 5) Multi-element St_R_Smite (Fire|Light = 9)
                int smiteTags = (int)(DescriptionTags.Fire | DescriptionTags.Light);
                AssertEqual(9, smiteTags, "St_R_Smite Fire|Light tag mask must be 9.");
                AssertEqual(GemRegistry.ElementFire, ColdStartSolver.InferElementFromTags(smiteTags), "InferElementFromTags(Fire|Light) must not return -1.");
                AssertTrue(ColdStartSolver.TagsMatchElement(smiteTags, GemRegistry.ElementFire), "Smite tags must match Fire.");
                AssertTrue(ColdStartSolver.TagsMatchElement(smiteTags, GemRegistry.ElementLight), "Smite tags must match Light.");
                AssertFalse(ColdStartSolver.TagsMatchElement(smiteTags, GemRegistry.ElementCold), "Smite tags must not match Cold.");
            });

            Test("SocketOptimizer_AdmissibleUB_Apathy_Umbra_FireGate_AndCycleSafety", delegate
            {
                // 1) Admissible ComputeUpperBound: must NOT prune BareBase=100 + UncappedProc=200 + 2x CDR optimum!
                //    Current: Q(100 + 200 = 300), W(100), E(150*2 = 300) => Total = 700.
                //    Optimum: move Efficiency E -> Q => Q(100*2 + 200*2 = 600), W(100), E(150) => Total = 850 (+21.43%)!
                List<SocketSlotModel> ubSlots = new List<SocketSlotModel>
                {
                    new SocketSlotModel { SlotId = SkillSlotIds.Q, SkillName = "ProcQ", MaxCapacity = 2, ObservedBaseDps = 100f, ObservedHitRate = 2f, ObservedCastRate = 2f, CanReceiveCdr = true },
                    new SocketSlotModel { SlotId = SkillSlotIds.W, SkillName = "FillerW", MaxCapacity = 2, ObservedBaseDps = 100f, ObservedHitRate = 1f, ObservedCastRate = 1f, CanReceiveCdr = true },
                    new SocketSlotModel { SlotId = SkillSlotIds.E, SkillName = "BaseE", MaxCapacity = 1, ObservedBaseDps = 300f, ObservedHitRate = 0.5f, ObservedCastRate = 0.5f, CanReceiveCdr = true },
                };
                List<SocketGemModel> ubGems = new List<SocketGemModel>
                {
                    new SocketGemModel
                    {
                        TypeKey = "Gem_Test_Uncapped", DisplayName = "UncappedProc", CurrentSlotIndex = 0,
                        ObservedProcDps = 200f, TriggersOnHit = true,
                        Profile = new GemUpgradeProfile { GemKey = "Gem_Test_Uncapped", CurProcValue = 100f, InternalCooldownSeconds = 0f },
                    },
                    new SocketGemModel
                    {
                        TypeKey = "Gem_C_Efficiency", DisplayName = "Efficiency", CurrentSlotIndex = 2,
                        Profile = new GemUpgradeProfile { GemKey = "Gem_C_Efficiency", OldCdFactor = 0.5f, RequiresCdr = true },
                    },
                };
                List<SocketSwapRecommendation> ubRecs = SocketOptimizer.SolveOptimalSocketsCore(ubSlots, ubGems, 700f);
                AssertEqual(1, ubRecs.Count, "Admissible UB must NOT prune Efficiency E -> Q optimum.");
                AssertEqual("Gem_C_Efficiency", ubRecs[0].GemTypeKey, "Must recommend moving Efficiency.");
                AssertEqual(SkillSlotIds.Q, ubRecs[0].ToSlot, "Efficiency must move onto Q to double both base and uncapped proc.");
                AssertNear(150.0 / 700.0 * 100.0, ubRecs[0].BuildDpsGainPercent, 0.2, "Efficiency E -> Q must yield exact +21.43% build DPS.");

                // 2) Gem_E_Apathy (IsGlobalModifier == true): ZERO false swap gain off main DPS slot
                List<SocketSlotModel> apSlots = new List<SocketSlotModel>
                {
                    new SocketSlotModel { SlotId = SkillSlotIds.Q, SkillName = "ColdMain", MaxCapacity = 2, BaseElement = GemRegistry.ElementCold, ObservedBaseDps = 1000f },
                    new SocketSlotModel { SlotId = SkillSlotIds.W, SkillName = "UtilW", MaxCapacity = 2, BaseElement = -1, ObservedBaseDps = 100f },
                };
                List<SocketGemModel> apGems = new List<SocketGemModel>
                {
                    new SocketGemModel
                    {
                        TypeKey = "Gem_E_Apathy", DisplayName = "Apathy", CurrentSlotIndex = 0,
                        Profile = new GemUpgradeProfile { GemKey = "Gem_E_Apathy", CurModValue = 0.25f, IsReductionMod = true, IsGlobalModifier = true },
                    },
                };
                List<SocketSwapRecommendation> apRecs = SocketOptimizer.SolveOptimalSocketsCore(apSlots, apGems, 1100f);
                AssertEqual(0, apRecs.Count, "Gem_E_Apathy global -25% modifier must produce 0 false swap recommendations.");

                // 3) Gem_E_Umbra: NO non-Dark 0.35x damage penalty (equal 1000 bare DPS: FireQ Observed=1600 with 1.6x Umbra, DarkW Observed=1000 -> 0% swap gain)
                List<SocketSlotModel> umSlots = new List<SocketSlotModel>
                {
                    new SocketSlotModel { SlotId = SkillSlotIds.Q, SkillName = "FireQ", MaxCapacity = 2, BaseElement = GemRegistry.ElementFire, ObservedBaseDps = 1600f },
                    new SocketSlotModel { SlotId = SkillSlotIds.W, SkillName = "DarkW", MaxCapacity = 2, BaseElement = GemRegistry.ElementDark, ObservedBaseDps = 1000f },
                };
                List<SocketGemModel> umGems = new List<SocketGemModel>
                {
                    new SocketGemModel
                    {
                        TypeKey = "Gem_E_Umbra", DisplayName = "Umbra", CurrentSlotIndex = 0, ObservedUptime = 1f,
                        Profile = new GemUpgradeProfile { GemKey = "Gem_E_Umbra", CurModValue = 0.60f, SynergyElement = GemRegistry.ElementDark },
                    },
                };
                List<SocketSwapRecommendation> umRecs = SocketOptimizer.SolveOptimalSocketsCore(umSlots, umGems, 2600f);
                AssertEqual(0, umRecs.Count, "Gem_E_Umbra must NOT be penalized on non-Dark slots (0 swap recommendations).");

                // 4) Fire-gated Gem_E_Fever and Gem_R_Lava zeroed on non-Fire slots
                MethodInfo elemProcMethod = typeof(SocketOptimizer).GetMethod("ComputeElementProcFactor", BindingFlags.Static | BindingFlags.NonPublic);
                AssertNotNull(elemProcMethod, "SocketOptimizer.ComputeElementProcFactor must exist.");
                GemUpgradeProfile feverProf = new GemUpgradeProfile { GemKey = "Gem_E_Fever", CurProcValue = 200f, SynergyElement = GemRegistry.ElementFire };
                GemUpgradeProfile lavaProf = new GemUpgradeProfile { GemKey = "Gem_R_Lava", CurProcValue = 200f, SynergyElement = GemRegistry.ElementFire, InternalCooldownSeconds = 4f };
                AssertNear(0.0, (float)elemProcMethod.Invoke(null, new object[] { feverProf, GemRegistry.ElementCold, GemRegistry.ElementCold, (int)DescriptionTags.Cold }), 1e-5,
                    "Gem_E_Fever proc factor must be 0 on non-Fire slot.");
                AssertNear(1.0, (float)elemProcMethod.Invoke(null, new object[] { feverProf, GemRegistry.ElementFire, GemRegistry.ElementFire, (int)DescriptionTags.Fire }), 1e-5,
                    "Gem_E_Fever proc factor must be 1 on Fire slot.");
                AssertNear(0.0, (float)elemProcMethod.Invoke(null, new object[] { lavaProf, GemRegistry.ElementCold, GemRegistry.ElementCold, (int)DescriptionTags.Cold }), 1e-5,
                    "Gem_R_Lava proc factor must be 0 on non-Fire slot.");
                AssertNear(1.0, (float)elemProcMethod.Invoke(null, new object[] { lavaProf, GemRegistry.ElementFire, GemRegistry.ElementFire, (int)DescriptionTags.Fire }), 1e-5,
                    "Gem_R_Lava proc factor must be 1 on Fire slot.");

                List<SocketSlotModel> fgSlots = new List<SocketSlotModel>
                {
                    new SocketSlotModel { SlotId = SkillSlotIds.Q, SkillName = "FireSlow", MaxCapacity = 2, BaseElement = GemRegistry.ElementFire, ObservedBaseDps = 500f, ObservedHitRate = 1f, ObservedCastRate = 1f },
                    new SocketSlotModel { SlotId = SkillSlotIds.W, SkillName = "ColdFast", MaxCapacity = 2, BaseElement = GemRegistry.ElementCold, ObservedBaseDps = 500f, ObservedHitRate = 10f, ObservedCastRate = 10f },
                };
                List<SocketGemModel> fgGems = new List<SocketGemModel>
                {
                    new SocketGemModel { TypeKey = "Gem_E_Fever", DisplayName = "Fever", CurrentSlotIndex = 0, ObservedProcDps = 200f, TriggersOnHit = true, Profile = feverProf },
                    new SocketGemModel { TypeKey = "Gem_R_Lava", DisplayName = "Lava", CurrentSlotIndex = 0, ObservedProcDps = 100f, TriggersOnHit = false, Profile = lavaProf },
                };
                List<SocketSwapRecommendation> fgRecs = SocketOptimizer.SolveOptimalSocketsCore(fgSlots, fgGems, 1300f);
                AssertEqual(0, fgRecs.Count, "Fire-gated Fever & Lava must NOT move from Fire slot onto a 10x faster Cold slot.");

                // 5) DecomposeMovesIntoRecommendations must NOT mutate workingActive when a 2-cycle is skipped (< MinSwapGainPercent)
                Type pSlotType = typeof(SocketOptimizer).GetNestedType("PreparedSlot", BindingFlags.NonPublic);
                Type pGemType = typeof(SocketOptimizer).GetNestedType("PreparedGem", BindingFlags.NonPublic);
                MethodInfo decompMethod = typeof(SocketOptimizer).GetMethod("DecomposeMovesIntoRecommendations", BindingFlags.Static | BindingFlags.NonPublic);
                AssertNotNull(pSlotType, "SocketOptimizer.PreparedSlot must exist.");
                AssertNotNull(pGemType, "SocketOptimizer.PreparedGem must exist.");
                AssertNotNull(decompMethod, "SocketOptimizer.DecomposeMovesIntoRecommendations must exist.");

                SocketSlotModel dSlot0 = new SocketSlotModel { SlotId = SkillSlotIds.Q, SkillName = "ColdQ", MaxCapacity = 2, BaseElement = GemRegistry.ElementCold, ObservedBaseDps = 1000f };
                SocketSlotModel dSlot1 = new SocketSlotModel { SlotId = SkillSlotIds.W, SkillName = "ColdW", MaxCapacity = 2, BaseElement = GemRegistry.ElementCold, ObservedBaseDps = 1000f };
                SocketSlotModel dSlot2 = new SocketSlotModel { SlotId = SkillSlotIds.E, SkillName = "ColdE", MaxCapacity = 2, BaseElement = GemRegistry.ElementCold, ObservedBaseDps = 1000f };

                Array pSlotsArr = Array.CreateInstance(pSlotType, 3);
                SocketSlotModel[] rawSlots = new[] { dSlot0, dSlot1, dSlot2 };
                for (int i = 0; i < 3; i++)
                {
                    object ps = Activator.CreateInstance(pSlotType);
                    SetField(ps, "Model", rawSlots[i]);
                    SetField(ps, "BareBaseDps", 1000f);
                    SetField(ps, "BareHitRate", 1f);
                    SetField(ps, "BareCastRate", 1f);
                    pSlotsArr.SetValue(ps, i);
                }

                SocketGemModel gConv = new SocketGemModel
                {
                    TypeKey = "Gem_C_Sulfur", DisplayName = "SulfurConv", CurrentSlotIndex = 0, ObservedUptime = 1f,
                    Profile = new GemUpgradeProfile { GemKey = "Gem_C_Sulfur", ConvertElement = GemRegistry.ElementFire },
                };
                SocketGemModel gDummy = new SocketGemModel
                {
                    TypeKey = "Gem_Test_Tiny", DisplayName = "Tiny", CurrentSlotIndex = 1, ObservedUptime = 1f,
                    Profile = new GemUpgradeProfile { GemKey = "Gem_Test_Tiny", CurModValue = 0f },
                };
                SocketGemModel gFlame = new SocketGemModel
                {
                    TypeKey = "Gem_U_EternalFlame", DisplayName = "EternalFlame", CurrentSlotIndex = 2, ObservedUptime = 1f,
                    Profile = new GemUpgradeProfile { GemKey = "Gem_U_EternalFlame", CurModValue = 1.0f, SynergyElement = GemRegistry.ElementFire },
                };
                List<SocketGemModel> dGems = new List<SocketGemModel> { gConv, gDummy, gFlame };
                Array pGemsArr = Array.CreateInstance(pGemType, 3);
                for (int i = 0; i < 3; i++)
                {
                    object pg = Activator.CreateInstance(pGemType);
                    SetField(pg, "Model", dGems[i]);
                    pGemsArr.SetValue(pg, i);
                }

                // 2-cycle swaps gConv(0)<->gDummy(1) with 0% solo gain (skipped!), then 1-way moves gFlame 2->1.
                // If skipped 2-cycle mutated workingActive, gFlame 2->1 would falsely see Fire on slot 1 and emit a bogus recommendation!
                List<SocketSwapRecommendation> decompOut = new List<SocketSwapRecommendation>();
                decompMethod.Invoke(null, new object[]
                {
                    pSlotsArr, pGemsArr, dGems, dGems,
                    new int[] { 0, 1, 2 },
                    new int[] { 1, 0, 1 },
                    3000f,
                    decompOut,
                });
                AssertEqual(0, decompOut.Count, "Skipped 2-cycle must NOT mutate workingActive or trigger phantom Fire-synergy follow-up move.");
            });

            Test("DustBudgetSolver_BfsOuterCombos_2DParetoFrontier_AndMarginalOuterAttribution", delegate
            {
                // 1) Balanced BFS EnumerateOuterCombos explores gem 0 (Perfection) at k >= 2 alongside gem 1 (no DFS starvation!)
                Type candType = typeof(DustBudgetSolver).GetNestedType("GlobalStatGemCandidate", BindingFlags.NonPublic);
                MethodInfo enumMethod = typeof(DustBudgetSolver).GetMethod("EnumerateOuterCombos", BindingFlags.Static | BindingFlags.NonPublic);
                AssertNotNull(candType, "DustBudgetSolver.GlobalStatGemCandidate must exist.");
                AssertNotNull(enumMethod, "DustBudgetSolver.EnumerateOuterCombos must exist.");

                Type listType = typeof(List<>).MakeGenericType(candType);
                IList cands = (IList)Activator.CreateInstance(listType);
                for (int g = 0; g < 2; g++)
                {
                    object gc = Activator.CreateInstance(candType);
                    List<int> costs = new List<int>();
                    for (int s = 0; s < 12; s++) costs.Add(50);
                    SetField(gc, "TypeKey", g == 0 ? "Gem_L_Perfect" : "Gem_E_Might");
                    SetField(gc, "StepCosts", costs);
                    cands.Add(gc);
                }
                List<int[]> combos = (List<int[]>)enumMethod.Invoke(null, new object[] { cands, 10000 });
                AssertTrue(combos.Count > 24 && combos.Count <= 48, "BFS EnumerateOuterCombos should enumerate balanced frontier up to 48 states (got " + combos.Count + ").");
                bool hasPerfK2 = false;
                bool hasMixed = false;
                for (int i = 0; i < combos.Count; i++)
                {
                    if (combos[i][0] >= 2) hasPerfK2 = true;
                    if (combos[i][0] >= 2 && combos[i][1] >= 2) hasMixed = true;
                }
                AssertTrue(hasPerfK2, "Balanced BFS MUST explore Perfection (index 0) at k >= 2 (no DFS starvation).");
                AssertTrue(hasMixed, "Balanced BFS MUST explore mixed (k0 >= 2, k1 >= 2) combinations.");

                // 2) 2D (DirectMult, CdFactor) Pareto frontier preserved BEFORE merging UncappedProc frontier:
                //    Multi-axis gem has State A (cost 50, DirectMult=1.60, Cd=1.0 -> solo 160 DPS) and
                //    State B (cost 50, DirectMult=1.0, Cd=0.70 -> solo 142.86 DPS, lower solo 1D DPS!).
                //    Paired with pure UncappedProc gem (cost 50, +300 uncapped proc DPS):
                //    A+Proc = 100*1.6 + 300 = 460; B+Proc = (100+300)/0.70 = 571.43!
                DustBudgetProblem paretoProb = new DustBudgetProblem { AvailableDust = 100, BaselineTotalBuildDps = 100f };
                DustBudgetOuterScenario paretoSc = new DustBudgetOuterScenario { OuterDustCost = 0, NonSlotDps = 0f };
                DustBudgetSlotGroup pGrp = new DustBudgetSlotGroup { Slot = SkillSlotIds.Q, BaseDirectAndChainDps = 100f, CanReceiveCdr = true };

                DustBudgetItemCurve multiCurve = new DustBudgetItemCurve { IsSkill = false, Slot = SkillSlotIds.Q, TypeKey = "Gem_Test_Multi", DisplayName = "MultiAxis" };
                multiCurve.States.Add(new DustBudgetItemState { Steps = 0, Value = 100, CumulativeCost = 0, DirectMult = 1f, CdFactorRatio = 1f });
                multiCurve.States.Add(new DustBudgetItemState { Steps = 1, Value = 150, CumulativeCost = 50, DirectMult = 1.60f, CdFactorRatio = 1f });
                multiCurve.States.Add(new DustBudgetItemState { Steps = 1, Value = 151, CumulativeCost = 50, DirectMult = 1f, CdFactorRatio = 0.70f });

                DustBudgetItemCurve procCurve = new DustBudgetItemCurve { IsSkill = false, Slot = SkillSlotIds.Q, TypeKey = "Gem_Test_Proc", DisplayName = "UncappedProc" };
                procCurve.States.Add(new DustBudgetItemState { Steps = 0, Value = 100, CumulativeCost = 0, DirectMult = 1f, CdFactorRatio = 1f, UncappedProcDeltaDps = 0f });
                procCurve.States.Add(new DustBudgetItemState { Steps = 1, Value = 150, CumulativeCost = 50, DirectMult = 1f, CdFactorRatio = 1f, UncappedProcDeltaDps = 300f });

                pGrp.GemCurves.Add(multiCurve);
                pGrp.GemCurves.Add(procCurve);
                paretoSc.SlotGroups.Add(pGrp);
                paretoProb.Scenarios.Add(paretoSc);

                DustBudgetPlan paretoPlan = DustBudgetSolver.SolveExact2LayerDp(paretoProb);
                double expectedGainPct = ((100.0 + 300.0) / 0.70 - 100.0) / 100.0 * 100.0; // +471.43%
                AssertNear(expectedGainPct, paretoPlan.TotalBuildDpsPercent, 0.2,
                    "2D Pareto frontier must preserve high-CDR state B before merging UncappedProc (+471.43%, not +360%).");

                // 3) Non-equal marginal outer-step attribution (pro-rated by Step.GainBuildDpsPercent, NOT equal split!)
                DustBudgetProblem attrProb = new DustBudgetProblem { AvailableDust = 200, BaselineTotalBuildDps = 1000f };
                DustBudgetOuterScenario baseSc = new DustBudgetOuterScenario { OuterDustCost = 0, NonSlotDps = 1000f };
                DustBudgetOuterScenario outerSc = new DustBudgetOuterScenario { OuterDustCost = 200, NonSlotDps = 1250f }; // exact +25% outer gain
                outerSc.OuterSteps.Add(new DustBudgetStep
                {
                    IsSkill = false, Slot = SkillSlotIds.Q, TypeKey = "Gem_L_Perfect", DisplayName = "Perfection",
                    FromValue = 100, ToValue = 150, DustCost = 100, GainBuildDpsPercent = 18f,
                });
                outerSc.OuterSteps.Add(new DustBudgetStep
                {
                    IsSkill = false, Slot = SkillSlotIds.W, TypeKey = "Gem_C_Sulfur", DisplayName = "Sulfur",
                    FromValue = 100, ToValue = 150, DustCost = 100, GainBuildDpsPercent = 2f,
                });
                attrProb.Scenarios.Add(baseSc);
                attrProb.Scenarios.Add(outerSc);

                DustBudgetPlan attrPlan = DustBudgetSolver.SolveExact2LayerDp(attrProb);
                AssertEqual(2, attrPlan.Steps.Count, "Outer attribution plan must emit both outer steps.");
                AssertEqual("Gem_L_Perfect", attrPlan.Steps[0].TypeKey, "Higher-ROI outer step Perfection must be ordered first.");
                AssertNear(22.5, attrPlan.Steps[0].GainBuildDpsPercent, 1e-2, "Perfection must receive exact 18/20 * 25% = 22.5% attribution.");
                AssertNear(2.5, attrPlan.Steps[1].GainBuildDpsPercent, 1e-2, "Sulfur must receive exact 2/20 * 25% = 2.5% attribution.");
            });

            Test("DiagnosticsSwapFormatting_StripTmp_AndRunPersistenceSaveSyncResilience", delegate
            {
                Loc.SetThreadLanguage("en-US");
                try
                {
                    ScopeSummary emptySum = new ScopeSummary { EffectiveDamage = 1000f };
                    List<DamageSourceRow> emptySources = new List<DamageSourceRow>();
                    List<ModifierAttributionRow> emptyMods = new List<ModifierAttributionRow>();

                    // 1) BuildDiagnosticsAnalyzer 2-way swap formatting
                    SocketSwapRecommendation twoWay = new SocketSwapRecommendation
                    {
                        GemDisplayName = "Sulfur",
                        FromSlot = SkillSlotIds.Q,
                        SwapBackGemDisplayName = "Blossom",
                        ToSlot = SkillSlotIds.W,
                        IsTwoWaySwap = true,
                        BuildDpsGainPercent = 12.5f,
                    };
                    List<DiagnosticInsight> d2 = BuildDiagnosticsAnalyzer.Analyze(emptySum, emptySources, emptyMods, twoWay, null);
                    AssertTrue(d2.Count >= 1, "2-way swap must emit a DiagnosticInsight.");
                    AssertTrue(d2[0].Text.IndexOf("Sulfur [Q] <-> Blossom [W]", StringComparison.Ordinal) >= 0,
                        "2-way swap diagnostic text mismatch: " + d2[0].Text);

                    // 2) BuildDiagnosticsAnalyzer 3-cycle swap formatting
                    SocketSwapRecommendation cycle3 = new SocketSwapRecommendation
                    {
                        IsCycleSwap = true,
                        BuildDpsGainPercent = 45.0f,
                    };
                    cycle3.CycleSteps.Add(new SocketCycleStep { GemDisplayName = "Bleak", FromSlot = SkillSlotIds.E, ToSlot = SkillSlotIds.Q });
                    cycle3.CycleSteps.Add(new SocketCycleStep { GemDisplayName = "EternalFlame", FromSlot = SkillSlotIds.Q, ToSlot = SkillSlotIds.W });
                    cycle3.CycleSteps.Add(new SocketCycleStep { GemDisplayName = "Shatter", FromSlot = SkillSlotIds.W, ToSlot = SkillSlotIds.E });
                    List<DiagnosticInsight> d3 = BuildDiagnosticsAnalyzer.Analyze(emptySum, emptySources, emptyMods, cycle3, null);
                    AssertTrue(d3.Count >= 1, "3-cycle swap must emit a DiagnosticInsight.");
                    AssertTrue(d3[0].Text.IndexOf("Bleak[E→Q] | EternalFlame[Q→W] | Shatter[W→E]", StringComparison.Ordinal) >= 0,
                        "3-cycle swap diagnostic text mismatch: " + d3[0].Text);
                }
                finally
                {
                    Loc.SetThreadLanguage(null);
                }

                // 3) TooltipMarkerHelper.StripTmp & AppendToTmp dedup
                //    TMPro.TMP_Text..cctor calls new ProfilerMarker(string) (native icall inside CreateMarker).
                //    run-tests.ps1 shims ProfilerUnsafeUtility.CreateMarker* in headless UnityEngine.CoreModule.dll;
                //    only fall back to a Harmony ctor stub when running against an unshimmed UnityEngine.CoreModule.dll
                //    (patching a value-type ctor via MonoMod crashes Windows Unity Mono during process shutdown).
                Harmony tmpHarmony = null;
                try
                {
                    bool needsProfilerStub = false;
                    try
                    {
                        Unity.Profiling.ProfilerMarker probe = new Unity.Profiling.ProfilerMarker("sod.test.probe");
                        GC.KeepAlive(probe);
                    }
                    catch
                    {
                        needsProfilerStub = true;
                    }

                    if (needsProfilerStub)
                    {
                        tmpHarmony = new Harmony("sod.test.tmp_profiler_stub");
                        ConstructorInfo markerCtor = AccessTools.Constructor(typeof(Unity.Profiling.ProfilerMarker), new[] { typeof(string) });
                        if (markerCtor != null)
                        {
                            MethodInfo stub = typeof(SkillControlTests).GetMethod("StubProfilerMarkerCtorPrefix", BindingFlags.Static | BindingFlags.NonPublic);
                            tmpHarmony.Patch(markerCtor, new HarmonyMethod(stub));
                        }
                    }

                    TestTmpText tmp = CreateAliveUnityMock<TestTmpText>();
                    tmp.text = "Ground Essence Desc";
                    TooltipMarkerHelper.AppendToTmp(tmp, "Best: [Q] +12%");
                    AssertTrue(tmp.text.IndexOf("Ground Essence Desc", StringComparison.Ordinal) >= 0, "AppendToTmp must preserve base text.");
                    AssertTrue(tmp.text.IndexOf("Best: [Q] +12%", StringComparison.Ordinal) >= 0, "AppendToTmp must append advice block.");
                    TooltipMarkerHelper.AppendToTmp(tmp, "Best: [W] +18%");
                    AssertTrue(tmp.text.IndexOf("Best: [Q] +12%", StringComparison.Ordinal) < 0, "AppendToTmp must replace previous marked block.");
                    AssertTrue(tmp.text.IndexOf("Best: [W] +18%", StringComparison.Ordinal) >= 0, "AppendToTmp must contain latest marked block.");
                    TooltipMarkerHelper.StripTmp(tmp);
                    AssertEqual("Ground Essence Desc", tmp.text, "StripTmp must cleanly restore exact base text.");
                }
                finally
                {
                    if (tmpHarmony != null)
                    {
                        tmpHarmony.UnpatchAll("sod.test.tmp_profiler_stub");
                    }
                }

                // 4) RunPersistence.SaveSync exception resilience (unwritable path must be caught, never throw!)
                string blockerFile = Path.Combine(Path.GetTempPath(), "sod_sc_blocker_" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(blockerFile, "blocker");
                try
                {
                    ModConfig cfg = new ModConfig();
                    cfg.Normalize();
                    CombatLedger ledger = new CombatLedger(delegate { return cfg; });
                    ledger.RecordDamage(MakeDamageEvent("steam:1", SkillSlotIds.Q, "St_Q_GoldenBurst", 100f, 1f));
                    AssertTrue(ledger.Revision > 0, "Ledger revision must advance after RecordDamage.");

                    RunPersistence rp = (RunPersistence)FormatterServices.GetUninitializedObject(typeof(RunPersistence));
                    SetField(rp, "_ledger", ledger);
                    SetField(rp, "_writeGate", new object());
                    SetField(rp, "_runsDir", Path.Combine(blockerFile, "cannot_create_dir"));
                    SetField(rp, "_boundRunId", "run_fail_test");
                    SetField(rp, "_savedRevision", -1L);
                    SetField(rp, "_queuedRevision", -1L);

                    // Must NOT throw IOException/UnauthorizedAccessException out of SaveSync()
                    // (Silence Unity 6 DebugLogHandler in headless Mono since Internal_Log uses ReadOnlySpan marshalling.)
                    bool prevLogEnabled = Debug.unityLogger.logEnabled;
                    Debug.unityLogger.logEnabled = false;
                    try
                    {
                        rp.SaveSync();
                    }
                    finally
                    {
                        Debug.unityLogger.logEnabled = prevLogEnabled;
                    }

                    FieldInfo savedRevField = typeof(RunPersistence).GetField("_savedRevision", BindingFlags.Instance | BindingFlags.NonPublic);
                    AssertEqual(-1L, savedRevField.GetValue(rp), "Failed SaveSync must leave _savedRevision untouched (-1).");
                }
                finally
                {
                    try { if (File.Exists(blockerFile)) File.Delete(blockerFile); } catch { }
                }
            });
        }

        // =========================================================================
        // SUITE 16: Progressive Experience Tiers & 3-Level Tooltip Disclosure
        // =========================================================================
        private static void RunSuite16_ProgressiveExperienceTiers()
        {
            Test("ModConfig_V11Migration_AndApplyExperienceTierPresets", delegate
            {
                // 1) Default new config starts in L2 Standard with all granular hints enabled and EnableSkillControl=false (Zero-[MOD] Cross-Play safe)
                ModConfig fresh = new ModConfig();
                fresh.Normalize();
                AssertEqual(12, fresh.ConfigVersion, "Fresh config must migrate to ConfigVersion 12.");
                AssertTrue(!fresh.EnableSkillControl, "Fresh install must default EnableSkillControl to false (Cross-Play safe).");
                AssertEqual(ExperienceTiers.Standard, fresh.ExperienceTier, "Default ExperienceTier must be Standard.");
                AssertEqual(ExperienceTiers.Standard, fresh.TooltipDetailLevel, "Default TooltipDetailLevel must be Standard.");
                AssertTrue(!fresh.ExpandAdvancedSettings, "Advanced settings must start collapsed in Standard.");
                AssertTrue(fresh.ShowChaosRewardPreview && fresh.ShowDragSwapPreview && fresh.ShowFloorDropAdvice
                    && fresh.ShowTooltipCostRoi && fresh.ShowTooltipHoldDetailsHint,
                    "All new v11 granular hint toggles must default true.");

                // 2) v9 -> v12 migration preserves user's custom toggles (incl. saved EnableSkillControl=true) while initializing tier + new hint fields
                ModConfig v9 = new ModConfig
                {
                    ConfigVersion = 9,
                    EnableSkillControl = true,
                    ExperienceTier = "invalid_tier",
                    TooltipDetailLevel = null,
                    HudMode = HudModes.Support,
                    ShowBuildDiagnostics = false,
                    ShowChaosRewardPreview = false,
                };
                v9.Normalize();
                AssertEqual(12, v9.ConfigVersion, "v9 must migrate to v12.");
                AssertTrue(v9.EnableSkillControl, "v9/v11 -> v12 migration must preserve user's saved EnableSkillControl=true.");
                AssertEqual(ExperienceTiers.Standard, v9.ExperienceTier, "Invalid ExperienceTier must normalize to Standard.");
                AssertEqual(ExperienceTiers.Standard, v9.TooltipDetailLevel, "Null TooltipDetailLevel must inherit normalized ExperienceTier.");
                AssertEqual(HudModes.Support, v9.HudMode, "v9 -> v12 migration must NOT overwrite user's existing HudMode.");
                AssertTrue(!v9.ShowBuildDiagnostics, "v9 -> v12 migration must NOT overwrite user's existing toggles.");
                AssertTrue(v9.ShowChaosRewardPreview, "v9 -> v12 migration must initialize newly introduced hint toggles to true.");

                // 2b) Disjoint patch partition verification: ReadOnly vs SkillControl
                Type[] scPatches = ShapeOfDreamsSkillControl.GetSkillControlPatchTypes();
                Type[] roPatches = ShapeOfDreamsSkillControl.GetReadOnlyPatchTypes();
                Type[] allPatches = ShapeOfDreamsSkillControl.GetAllPatchTypes();
                AssertEqual(4, scPatches.Length, "Exactly 4 AutoCast patches belong in SkillControl group.");
                HashSet<Type> roSet = new HashSet<Type>(roPatches);
                for (int pi = 0; pi < scPatches.Length; pi++)
                {
                    AssertTrue(!roSet.Contains(scPatches[pi]), "AutoCast patch must NOT exist in ReadOnly patch set: " + scPatches[pi].Name);
                }
                AssertEqual(roPatches.Length + scPatches.Length, allPatches.Length, "AllPatchTypes must equal ReadOnly + SkillControl.");

                // 3) ApplyExperienceTier(Lite)
                fresh.ApplyExperienceTier(ExperienceTiers.Lite);
                AssertEqual(ExperienceTiers.Lite, fresh.ExperienceTier, "Lite tier set.");
                AssertEqual(ExperienceTiers.Lite, fresh.TooltipDetailLevel, "Lite tooltip detail set.");
                AssertEqual(HudModes.Minimal, fresh.HudMode, "Lite preset must switch HUD to Minimal.");
                AssertTrue(fresh.HudOutOfCombatFade, "Lite preset must enable out-of-combat HUD fade.");
                AssertTrue(!fresh.ShowBuildSynergyPreview, "Lite preset must hide passive hover clutter.");
                AssertTrue(!fresh.ShowBuildDiagnostics, "Lite preset must hide diagnostic radar by default.");
                AssertTrue(!fresh.ExpandAdvancedSettings, "Lite preset must collapse advanced settings.");
                AssertTrue(fresh.TrackProcessorContributions && fresh.TrackFormulaBreakdown,
                    "Lite preset must keep underlying telemetry accuracy intact.");

                // 4) ApplyExperienceTier(Expert)
                fresh.ApplyExperienceTier(ExperienceTiers.Expert);
                AssertEqual(ExperienceTiers.Expert, fresh.ExperienceTier, "Expert tier set.");
                AssertEqual(ExperienceTiers.Expert, fresh.TooltipDetailLevel, "Expert tooltip detail set.");
                AssertEqual(HudModes.Standard, fresh.HudMode, "Expert preset must use Standard HUD.");
                AssertTrue(!fresh.HudOutOfCombatFade, "Expert preset must keep HUD visible out of combat.");
                AssertTrue(fresh.ShowBuildSynergyPreview && fresh.ShowBuildDiagnostics, "Expert preset must enable synergy & diagnostics.");
                AssertTrue(fresh.ExpandAdvancedSettings, "Expert preset must auto-expand advanced settings.");

                // 5) Independent TooltipDetailLevel override survives Normalize()
                fresh.TooltipDetailLevel = ExperienceTiers.Lite;
                fresh.Normalize();
                AssertEqual(ExperienceTiers.Expert, fresh.ExperienceTier, "ExperienceTier remains Expert.");
                AssertEqual(ExperienceTiers.Lite, fresh.TooltipDetailLevel, "Independent TooltipDetailLevel override must persist.");

                // 6) Cycle helper
                AssertEqual(ExperienceTiers.Standard, ExperienceTiers.Next(ExperienceTiers.Lite), "Lite -> Standard.");
                AssertEqual(ExperienceTiers.Expert, ExperienceTiers.Next(ExperienceTiers.Standard), "Standard -> Expert.");
                AssertEqual(ExperienceTiers.Lite, ExperienceTiers.Next(ExperienceTiers.Expert), "Expert -> Lite.");
            });

            Test("TooltipRenderer_Render_ThreeTierProgressiveStepUp", delegate
            {
                Loc.SetThreadLanguage("en-US");
                try
                {
                    ImpactReport rep = new ImpactReport
                    {
                        HeaderTitle = "Upgrade Impact",
                        Mode = PredictionMode.TelemetryCalibrated,
                        SampleCount = 42,
                        BuildRank = 1,
                        BuildRankTotal = 6,
                        WholeBuildDpsPercent = 14.5f,
                        SlotOutputPercent = 28.0f,
                        CostCurrency = "Dust",
                        DreamDustCost = 45,
                        DustRoiPercentPer100 = 32.2f,
                        PrimaryHit = MetricChange.Create("Avg hit", MetricKind.Damage, 200f, 256f),
                        CooldownChange = MetricChange.Create("Cooldown", MetricKind.Cooldown, 6f, 5.2f),
                    };
                    rep.DetailMetrics.Add(MetricChange.Create("Direct share", MetricKind.Percent, 0.50f, 0.60f));
                    rep.Notes.Add("Causal formula note");

                    // L1 Lite (not holding Show Details): 1-line verdict, no calibrated badge, no PrimaryHit/Details/Notes, shows step-up hint
                    string l1 = TooltipRenderer.Render(rep, ExperienceTiers.Lite, false);
                    AssertTrue(l1.IndexOf("#1/6 Best", StringComparison.Ordinal) >= 0, "L1 must keep #1 rank badge: " + l1);
                    AssertTrue(l1.IndexOf("+14.5%", StringComparison.Ordinal) >= 0, "L1 must show Build DPS verdict: " + l1);
                    AssertTrue(l1.IndexOf("Calibrated", StringComparison.Ordinal) < 0, "L1 must omit technical calibration badge: " + l1);
                    AssertTrue(l1.IndexOf("Avg hit", StringComparison.Ordinal) < 0, "L1 must hide core hit breakdown until Show Details held: " + l1);
                    AssertTrue(l1.IndexOf("Causal formula note", StringComparison.Ordinal) < 0, "L1 must hide technical notes: " + l1);
                    AssertTrue(l1.IndexOf("Hold Show Details for more", StringComparison.Ordinal) >= 0, "L1 must show progressive hint: " + l1);

                    // L1 Lite + holding Show Details: steps up to L2 Standard (shows badge + Avg hit + ROI, still hides DetailMetrics/Notes)
                    string l1Held = TooltipRenderer.Render(rep, ExperienceTiers.Lite, true);
                    AssertTrue(l1Held.IndexOf("Calibrated · 42 hits", StringComparison.Ordinal) >= 0, "L1+Details must show calibration badge: " + l1Held);
                    AssertTrue(l1Held.IndexOf("Avg hit", StringComparison.Ordinal) >= 0, "L1+Details must show core metrics: " + l1Held);
                    AssertTrue(l1Held.IndexOf("Causal formula note", StringComparison.Ordinal) < 0, "L1+Details steps to L2 (not L3): " + l1Held);

                    // L2 Standard (not holding Show Details): shows badge + ROI + core metrics + breakdown hint
                    string l2 = TooltipRenderer.Render(rep, ExperienceTiers.Standard, false);
                    AssertTrue(l2.IndexOf("Avg hit", StringComparison.Ordinal) >= 0, "L2 must show core metrics.");
                    AssertTrue(l2.IndexOf("Hold Show Details for breakdown", StringComparison.Ordinal) >= 0, "L2 must show breakdown cue.");
                    AssertTrue(l2.IndexOf("Causal formula note", StringComparison.Ordinal) < 0, "L2 must keep Notes behind Show Details.");

                    // L2 Standard + holding Show Details -> L3 full breakdown
                    string l2Held = TooltipRenderer.Render(rep, ExperienceTiers.Standard, true);
                    AssertTrue(l2Held.IndexOf("Direct share", StringComparison.Ordinal) >= 0, "L2+Details must render DetailMetrics.");
                    AssertTrue(l2Held.IndexOf("Causal formula note", StringComparison.Ordinal) >= 0, "L2+Details must render Notes.");

                    // L3 Expert (not holding Show Details): always expanded with zero hold-key cue
                    string l3 = TooltipRenderer.Render(rep, ExperienceTiers.Expert, false);
                    AssertTrue(l3.IndexOf("Direct share", StringComparison.Ordinal) >= 0, "L3 must always render DetailMetrics.");
                    AssertTrue(l3.IndexOf("Causal formula note", StringComparison.Ordinal) >= 0, "L3 must always render Notes.");
                    AssertTrue(l3.IndexOf("Hold Show Details", StringComparison.Ordinal) < 0, "L3 must not print Hold Show Details prompt.");

                    // Utility-only report in L1 Lite must still show its top primary metric (never blank)
                    ImpactReport util = new ImpactReport { HeaderTitle = "Upgrade Impact" };
                    util.PrimaryMetrics.Add(MetricChange.Create("Shield", MetricKind.Shield, 120f, 180f));
                    string utilL1 = TooltipRenderer.Render(util, ExperienceTiers.Lite, false);
                    AssertTrue(utilL1.IndexOf("Shield", StringComparison.Ordinal) >= 0, "L1 utility fallback must render top metric: " + utilL1);
                }
                finally
                {
                    Loc.SetThreadLanguage(null);
                }
            });

            Test("TooltipRenderer_GroundGem_AndChaosReward_ProgressiveTiers", delegate
            {
                Loc.SetThreadLanguage("en-US");
                try
                {
                    // 1) Ground gem advice (Keep/Equip wins over Dismantle)
                    GroundGemAdvice advKeep = new GroundGemAdvice
                    {
                        IsCalibrated = true,
                        BestSlot = SkillSlotIds.Q,
                        BestSkillName = "Fireball",
                        BestBuildDpsPercent = 16.4f,
                        RunnerUpSlot = SkillSlotIds.W,
                        RunnerUpSkillName = "IceBolt",
                        RunnerUpBuildDpsPercent = 7.1f,
                        ShopGoldCost = 200,
                        ShopGoldRoiPer100 = 8.2f,
                        DismantleDustAmount = 45,
                        DismantleEquivalentBuildDpsPercent = 6.0f,
                        BestUpgradeWithDismantleName = "Fireball",
                    };

                    string gL1 = TooltipRenderer.RenderGroundGemAdvice(advKeep, ExperienceTiers.Lite, false);
                    AssertTrue(gL1.IndexOf("Fireball", StringComparison.Ordinal) >= 0 && gL1.IndexOf("+16.4%", StringComparison.Ordinal) >= 0, "L1 ground advice must show best socket.");
                    AssertTrue(gL1.IndexOf("#2", StringComparison.Ordinal) < 0, "L1 ground advice must hide #2 runner-up.");
                    AssertTrue(gL1.IndexOf("Shop 200g", StringComparison.Ordinal) < 0, "L1 ground advice must hide shop gold ROI.");
                    AssertTrue(gL1.IndexOf("Hold Show Details for runner-up", StringComparison.Ordinal) >= 0, "L1 ground advice must show step-up cue.");

                    string gL2 = TooltipRenderer.RenderGroundGemAdvice(advKeep, ExperienceTiers.Standard, false);
                    AssertTrue(gL2.IndexOf("#2", StringComparison.Ordinal) >= 0, "L2 ground advice must show #2 runner-up.");
                    AssertTrue(gL2.IndexOf("Shop 200g", StringComparison.Ordinal) >= 0, "L2 ground advice must show shop gold ROI.");
                    AssertTrue(gL2.IndexOf("Verdict:", StringComparison.Ordinal) < 0, "L2 ground advice reserves explicit verdict for L3 / Show Details.");

                    string gL3 = TooltipRenderer.RenderGroundGemAdvice(advKeep, ExperienceTiers.Expert, false);
                    AssertTrue(gL3.IndexOf("Verdict: Keep/Equip (+10.4% DPS over dismantle)", StringComparison.Ordinal) >= 0,
                        "L3 ground advice must show Keep/Equip verdict: " + gL3);

                    // Dismantle wins case
                    GroundGemAdvice advDismantle = new GroundGemAdvice
                    {
                        IsCalibrated = true,
                        BestSlot = SkillSlotIds.Q,
                        BestSkillName = "Fireball",
                        BestBuildDpsPercent = 4.0f,
                        DismantleDustAmount = 60,
                        DismantleEquivalentBuildDpsPercent = 11.5f,
                        BestUpgradeWithDismantleName = "Fireball",
                    };
                    string gL3Dismantle = TooltipRenderer.RenderGroundGemAdvice(advDismantle, ExperienceTiers.Expert, false);
                    AssertTrue(gL3Dismantle.IndexOf("Verdict: Dismantle & reinvest (+7.5% DPS)", StringComparison.Ordinal) >= 0,
                        "L3 ground advice must show Dismantle verdict: " + gL3Dismantle);

                    // 2) Compact floor-drop advice
                    string cL1 = TooltipRenderer.RenderCompactGroundGemAdvice(advKeep, ExperienceTiers.Lite);
                    AssertTrue(cL1.IndexOf("Fireball", StringComparison.Ordinal) >= 0, "Compact L1 must show best socket.");
                    AssertTrue(cL1.IndexOf("Dismantle", StringComparison.Ordinal) < 0, "Compact L1 must stay 1 line (no dismantle line).");

                    string cL2 = TooltipRenderer.RenderCompactGroundGemAdvice(advKeep, ExperienceTiers.Standard);
                    AssertTrue(cL2.IndexOf("Dismantle +45 dust", StringComparison.Ordinal) >= 0, "Compact L2 must include dismantle line.");

                    // 3) Chaos reward card
                    ImpactReport chaos = new ImpactReport
                    {
                        HeaderTitle = "Chaos Impact",
                        Mode = PredictionMode.TelemetryCalibrated,
                        WholeBuildDpsPercent = 12.0f,
                    };
                    chaos.StatChanges.Add(MetricChange.Create("Crit", MetricKind.Percent, 0.20f, 0.40f));
                    chaos.Notes.Add("Primary chaos note");
                    chaos.Notes.Add("Extra expert chaos note");

                    string chL1 = TooltipRenderer.RenderChaosReward(chaos, ExperienceTiers.Lite, false);
                    AssertTrue(chL1.IndexOf("+12%", StringComparison.Ordinal) >= 0, "Chaos L1 must show Build DPS.");
                    AssertTrue(chL1.IndexOf("[Calibrated]", StringComparison.Ordinal) < 0, "Chaos L1 must omit badge.");
                    AssertTrue(chL1.IndexOf("Primary chaos note", StringComparison.Ordinal) < 0, "Chaos L1 must omit extra note when headline present.");

                    string chL2 = TooltipRenderer.RenderChaosReward(chaos, ExperienceTiers.Standard, false);
                    AssertTrue(chL2.IndexOf("[Calibrated]", StringComparison.Ordinal) >= 0, "Chaos L2 must include badge.");
                    AssertTrue(chL2.IndexOf("Primary chaos note", StringComparison.Ordinal) >= 0, "Chaos L2 must include first note.");
                    AssertTrue(chL2.IndexOf("Extra expert chaos note", StringComparison.Ordinal) < 0, "Chaos L2 must omit extra notes.");

                    string chL3 = TooltipRenderer.RenderChaosReward(chaos, ExperienceTiers.Expert, false);
                    AssertTrue(chL3.IndexOf("Crit +20pp", StringComparison.Ordinal) >= 0, "Chaos L3 must include StatChanges: " + chL3);
                    AssertTrue(chL3.IndexOf("Extra expert chaos note", StringComparison.Ordinal) >= 0, "Chaos L3 must include extra notes: " + chL3);
                }
                finally
                {
                    Loc.SetThreadLanguage(null);
                }
            });

            Test("GranularHintSwitches_AllOnOff_CostRoiSuppression_AndSaveManagerHotkeySafety", delegate
            {
                // 1) SetAllHintsEnabled(false / true) toggles all 10 hint switches cleanly
                ModConfig cfg = new ModConfig();
                cfg.Normalize();
                cfg.SetAllHintsEnabled(false);
                AssertTrue(!cfg.ShowUpgradeImpactPreview && !cfg.ShowTooltipRankBadge && !cfg.ShowChaosRewardPreview
                    && !cfg.ShowDragSwapPreview && !cfg.ShowGroundGemAdvice && !cfg.ShowFloorDropAdvice
                    && !cfg.ShowBuildSynergyPreview && !cfg.ShowBuildDiagnostics
                    && !cfg.ShowTooltipCostRoi && !cfg.ShowTooltipHoldDetailsHint,
                    "SetAllHintsEnabled(false) must turn off all 10 hint toggles.");
                cfg.SetAllHintsEnabled(true);
                AssertTrue(cfg.ShowUpgradeImpactPreview && cfg.ShowTooltipRankBadge && cfg.ShowChaosRewardPreview
                    && cfg.ShowDragSwapPreview && cfg.ShowGroundGemAdvice && cfg.ShowFloorDropAdvice
                    && cfg.ShowBuildSynergyPreview && cfg.ShowBuildDiagnostics
                    && cfg.ShowTooltipCostRoi && cfg.ShowTooltipHoldDetailsHint,
                    "SetAllHintsEnabled(true) must turn on all 10 hint toggles.");

                // 2) showCostRoi=false & showHoldHint=false suppress ROI, dismantle, and footer hold hints
                Loc.SetThreadLanguage("en-US");
                try
                {
                    ImpactReport rep = new ImpactReport
                    {
                        HeaderTitle = "Upgrade Impact",
                        Mode = PredictionMode.TelemetryCalibrated,
                        SampleCount = 20,
                        WholeBuildDpsPercent = 11.2f,
                        CostCurrency = "Dust",
                        DreamDustCost = 50,
                        DustRoiPercentPer100 = 22.4f,
                    };
                    rep.Notes.Add("Hidden note");
                    string noRoiNoHold = TooltipRenderer.Render(rep, ExperienceTiers.Standard, false, false, false);
                    AssertTrue(noRoiNoHold.IndexOf("+11.2%", StringComparison.Ordinal) >= 0, "DPS verdict stays visible.");
                    AssertTrue(noRoiNoHold.IndexOf("/100 dust", StringComparison.Ordinal) < 0, "showCostRoi=false must hide dust ROI: " + noRoiNoHold);
                    AssertTrue(noRoiNoHold.IndexOf("Hold Show Details", StringComparison.Ordinal) < 0, "showHoldHint=false must hide footer cue: " + noRoiNoHold);

                    GroundGemAdvice adv = new GroundGemAdvice
                    {
                        IsCalibrated = true,
                        BestSlot = SkillSlotIds.Q,
                        BestSkillName = "Fireball",
                        BestBuildDpsPercent = 14.0f,
                        RunnerUpSlot = SkillSlotIds.W,
                        RunnerUpSkillName = "IceBolt",
                        RunnerUpBuildDpsPercent = 5.0f,
                        ShopGoldCost = 180,
                        ShopGoldRoiPer100 = 7.8f,
                        DismantleDustAmount = 45,
                        DismantleEquivalentBuildDpsPercent = 6.0f,
                        BestUpgradeWithDismantleName = "Fireball",
                    };
                    string gNoRoi = TooltipRenderer.RenderGroundGemAdvice(adv, ExperienceTiers.Expert, false, false, false);
                    AssertTrue(gNoRoi.IndexOf("Shop 180g", StringComparison.Ordinal) < 0, "showCostRoi=false must hide shop gold.");
                    AssertTrue(gNoRoi.IndexOf("Dismantle", StringComparison.Ordinal) < 0, "showCostRoi=false must hide dismantle & verdict.");
                    string gL1NoHold = TooltipRenderer.RenderGroundGemAdvice(adv, ExperienceTiers.Lite, false, false, false);
                    AssertTrue(gL1NoHold.IndexOf("Hold Show Details", StringComparison.Ordinal) < 0, "showHoldHint=false must hide L1 ground cue.");
                    string cNoRoi = TooltipRenderer.RenderCompactGroundGemAdvice(adv, ExperienceTiers.Standard, false);
                    AssertTrue(cNoRoi.IndexOf("Dismantle", StringComparison.Ordinal) < 0, "Compact showCostRoi=false must hide dismantle line.");
                }
                finally
                {
                    Loc.SetThreadLanguage(null);
                }

                // 3) Default hotkeys do not collide with save-manager (F5/F8/F9), and duplicate-F6 fallback picks F10 (not F8!)
                ModConfig hkCfg = new ModConfig();
                AssertTrue(hkCfg.ToggleWindowKey == KeyCode.F7 && hkCfg.ResetStatsKey == KeyCode.F6,
                    "Default hotkeys must stay F7/F6 (disjoint from save-manager F5/F8/F9).");
                hkCfg.ToggleWindowKey = KeyCode.F6;
                hkCfg.ResetStatsKey = KeyCode.F6;
                MethodInfo ensureDistinct = typeof(ShapeOfDreamsSkillControl).GetMethod(
                    "EnsureDistinctHotkeys", BindingFlags.Static | BindingFlags.NonPublic);
                AssertNotNull(ensureDistinct, "EnsureDistinctHotkeys must exist.");
                ensureDistinct.Invoke(null, new object[] { hkCfg });
                AssertEqual(KeyCode.F10, hkCfg.ResetStatsKey,
                    "Duplicate-F6 fallback must resolve to F10 (never save-manager's F8).");
            });
        }
    }
}
