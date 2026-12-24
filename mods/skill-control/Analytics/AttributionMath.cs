using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSkillControl
{
    public struct StepAttribution
    {
        public float CounterfactualDelta;
        public float ShapleyDelta;
        public float EffectiveMultiplier;
    }

    /// <summary>
    /// Exact, order-independent attribution engine for DamageData processor pipelines matching Dew.Core IL:
    ///   D_pre = max(0, entryOriginal * prod(raw_i) + entryFlat + sum(flat_i)) * (entryAmp * entryRed * prod(amp_i * red_i))
    ///   D_eff = D_pre * resolveRatio   (no arbitrary upper clamp — negative armor works!)
    ///
    /// - CounterfactualDelta uses closed-form exact removal difference (zero flat*mult double counting).
    /// - ShapleyDelta splits additive/multiplicative interactions symmetrically across entry multipliers.
    /// - Zeroing steps (raw_i == 0 or amp_i*red_i == 0) properly receive negative impact even when preDefense == 0.
    /// </summary>
    public static class AttributionMath
    {
        [ThreadStatic]
        private static double[] _rawLogScratch;

        [ThreadStatic]
        private static double[] _arLogScratch;

        public static void Compute(
            float entryOriginal,
            float preDefense,
            float effectiveDamage,
            IList<ProcessorStep> steps,
            StepAttribution[] output)
        {
            Compute(entryOriginal, 0f, 1f, 1f, preDefense, effectiveDamage, steps, output);
        }

        public static void Compute(
            float entryOriginal,
            float entryFlat,
            float entryAmp,
            float entryRed,
            float preDefense,
            float effectiveDamage,
            IList<ProcessorStep> steps,
            StepAttribution[] output)
        {
            if (steps == null || output == null || steps.Count == 0) return;
            int count = steps.Count;
            if (output.Length < count)
            {
                throw new ArgumentException("Output array is shorter than step count.");
            }

            if (entryOriginal < 0f || float.IsNaN(entryOriginal) || float.IsInfinity(entryOriginal)) entryOriginal = 0f;
            if (float.IsNaN(entryFlat) || float.IsInfinity(entryFlat)) entryFlat = 0f;
            if (entryAmp < 0f || float.IsNaN(entryAmp) || float.IsInfinity(entryAmp)) entryAmp = 1f;
            if (entryRed < 0f || float.IsNaN(entryRed) || float.IsInfinity(entryRed)) entryRed = 1f;
            if (preDefense < 0f || float.IsNaN(preDefense) || float.IsInfinity(preDefense)) preDefense = 0f;
            if (effectiveDamage < 0f || float.IsNaN(effectiveDamage) || float.IsInfinity(effectiveDamage)) effectiveDamage = 0f;

            double entryMult = (double)entryAmp * (double)entryRed;
            double sumFlats = 0.0;
            double rawProd = 1.0;
            double nonZeroRawProd = 1.0;
            int rawZeroCount = 0;
            int rawActiveCount = 0;

            double arProd = 1.0;
            double nonZeroArProd = 1.0;
            double smProd = 1.0;
            int arZeroCount = 0;
            int arActiveCount = 0;

            EnsureScratch(count);
            double[] rawLogs = _rawLogScratch;
            double[] arLogs = _arLogScratch;
            double sumRawLogs = 0.0;
            double sumArLogs = 0.0;

            for (int i = 0; i < count; i++)
            {
                ProcessorStep s = steps[i];
                double flat = IsFinite(s.FlatDelta) ? s.FlatDelta : 0.0;
                double raw = SafeFactor(s.RawFactor);
                double sm = SafeShieldMult(s.ShieldMultFactor);
                double ar = SafeFactor(s.AmpFactor) * SafeFactor(s.RedFactor) * sm;
                if (!IsFinite(ar) || ar < 0.0) ar = 1.0;

                sumFlats += flat;
                rawProd *= raw;
                arProd *= ar;
                smProd *= sm;

                if (raw <= 0.000001)
                {
                    rawZeroCount++;
                    rawLogs[i] = 0.0;
                }
                else
                {
                    nonZeroRawProd *= raw;
                    double w = Math.Log(raw);
                    rawLogs[i] = w;
                    sumRawLogs += w;
                }
                if (Math.Abs(raw - 1.0) > 0.000001) rawActiveCount++;

                if (ar <= 0.000001)
                {
                    arZeroCount++;
                    arLogs[i] = 0.0;
                }
                else
                {
                    nonZeroArProd *= ar;
                    double w = Math.Log(ar);
                    arLogs[i] = w;
                    sumArLogs += w;
                }
                if (Math.Abs(ar - 1.0) > 0.000001) arActiveCount++;
            }

            double baseInner = Math.Max(0.0, (double)entryOriginal + (double)entryFlat);
            double rawOnlyInner = Math.Max(0.0, (double)entryOriginal * rawProd + (double)entryFlat);
            double flatOnlyInner = Math.Max(0.0, (double)entryOriginal + (double)entryFlat + sumFlats);
            double bothInner = Math.Max(0.0, (double)entryOriginal * rawProd + (double)entryFlat + sumFlats);

            double totalOuterMult = entryMult * arProd;
            double modelPre = bothInner * totalOuterMult;

            bool anyZero = rawZeroCount > 0 || arZeroCount > 0;
            double effectivePreDenom = (double)preDefense * smProd;
            double resolveRatio = effectivePreDenom > 0.000001 ? ((double)effectiveDamage / effectivePreDenom) : 0.0;
            double cfScale = effectivePreDenom > 0.000001 ? resolveRatio : (anyZero ? 1.0 : 0.0);

            // Symmetric 2-stage Shapley decomposition:
            //   Inner stage (raw vs flat): deltaRawInner + deltaFlatInner == bothInner - baseInner
            //   Outer stage (inner vs amp*red): totalInnerGain + totalArGain == modelPre - baseInner * entryMult
            double deltaRawInner = 0.5 * ((rawOnlyInner - baseInner) + (bothInner - flatOnlyInner));
            double deltaFlatInner = 0.5 * ((flatOnlyInner - baseInner) + (bothInner - rawOnlyInner));

            double avgOuterMult = 0.5 * (1.0 + arProd) * entryMult;
            double avgInnerVal = 0.5 * (baseInner + bothInner) * entryMult;

            bool fullRawZero = rawZeroCount > 0 && bothInner <= 0.000001;
            double rawGainResolved = fullRawZero
                ? (-(double)entryOriginal * nonZeroRawProd * totalOuterMult * cfScale)
                : (deltaRawInner * avgOuterMult * cfScale);
            double flatGainResolved = (arZeroCount > 0 || fullRawZero) ? 0.0 : (deltaFlatInner * avgOuterMult * cfScale);
            double arGainResolved = arZeroCount > 0
                ? (-bothInner * entryMult * nonZeroArProd * cfScale)
                : (fullRawZero ? 0.0 : (avgInnerVal * (arProd - 1.0) * cfScale));

            double shRawSum = 0.0;
            double shArSum = 0.0;

            for (int i = 0; i < count; i++)
            {
                ProcessorStep s = steps[i];
                double flat = IsFinite(s.FlatDelta) ? s.FlatDelta : 0.0;
                double raw = SafeFactor(s.RawFactor);
                double ar = SafeFactor(s.AmpFactor) * SafeFactor(s.RedFactor) * SafeShieldMult(s.ShieldMultFactor);
                if (!IsFinite(ar) || ar < 0.0) ar = 1.0;

                // 1. Exact closed-form counterfactual removal impact.
                double otherRawProd = raw <= 0.000001
                    ? (rawZeroCount == 1 ? nonZeroRawProd : 0.0)
                    : (rawProd / raw);
                double otherArProd = ar <= 0.000001
                    ? (arZeroCount == 1 ? nonZeroArProd : 0.0)
                    : (arProd / ar);

                double withoutInner = Math.Max(0.0, (double)entryOriginal * otherRawProd + (double)entryFlat + sumFlats - flat);
                double withoutPre = withoutInner * (entryMult * otherArProd);
                double cf = (modelPre - withoutPre) * cfScale;

                // 2. Order-independent Shapley additive partition.
                double shFlat = 0.0;
                if (arZeroCount == 0 && !fullRawZero && Math.Abs(flat) > 0.000001)
                {
                    if (Math.Abs(sumFlats) > 0.000001)
                    {
                        shFlat = flatGainResolved * (flat / sumFlats);
                    }
                    else
                    {
                        // Cancelling flats (e.g. +50 and -50): symmetric allocation summing to 0.
                        shFlat = flat * avgOuterMult * cfScale;
                    }
                }

                double shRaw = 0.0;
                if (arZeroCount == 0)
                {
                    if (rawZeroCount > 0)
                    {
                        if (raw <= 0.000001)
                        {
                            shRaw = rawGainResolved / rawZeroCount;
                        }
                    }
                    else if (rawActiveCount > 0 && Math.Abs(raw - 1.0) > 0.000001)
                    {
                        if (Math.Abs(sumRawLogs) > 0.0001)
                        {
                            shRaw = rawGainResolved * (rawLogs[i] / sumRawLogs);
                        }
                        else
                        {
                            shRaw = (double)entryOriginal * avgOuterMult * cfScale * rawLogs[i];
                        }
                    }
                }
                shRawSum += shRaw;

                double shAr = 0.0;
                if (arZeroCount > 0)
                {
                    if (ar <= 0.000001)
                    {
                        shAr = arGainResolved / arZeroCount;
                    }
                }
                else if (!fullRawZero && arActiveCount > 0 && Math.Abs(ar - 1.0) > 0.000001)
                {
                    if (Math.Abs(sumArLogs) > 0.0001)
                    {
                        shAr = arGainResolved * (arLogs[i] / sumArLogs);
                    }
                    else
                    {
                        // Multipliers cancel to ~1.0 (e.g. x2.0 and x0.5): allocate symmetrically around 0.
                        shAr = avgInnerVal * cfScale * arLogs[i];
                    }
                }
                shArSum += shAr;

                StepAttribution attr = new StepAttribution();
                attr.CounterfactualDelta = SanitizeFloat(cf);
                attr.ShapleyDelta = SanitizeFloat(shFlat + shRaw + shAr);
                attr.EffectiveMultiplier = SanitizeFloat(raw * ar);
                output[i] = attr;
            }

            // Re-center tiny floating-point residual across active raw/ar multiplicative steps.
            if (arZeroCount == 0 && rawZeroCount == 0 && rawActiveCount > 0)
            {
                double residual = rawGainResolved - shRawSum;
                if (Math.Abs(residual) > 0.000001)
                {
                    double per = residual / rawActiveCount;
                    for (int i = 0; i < count; i++)
                    {
                        double raw = SafeFactor(steps[i].RawFactor);
                        if (Math.Abs(raw - 1.0) > 0.000001)
                        {
                            StepAttribution a = output[i];
                            a.ShapleyDelta = SanitizeFloat(a.ShapleyDelta + per);
                            output[i] = a;
                        }
                    }
                }
            }
            if (arZeroCount == 0 && !fullRawZero && arActiveCount > 0)
            {
                double residual = arGainResolved - shArSum;
                if (Math.Abs(residual) > 0.000001)
                {
                    double per = residual / arActiveCount;
                    for (int i = 0; i < count; i++)
                    {
                        double ar = SafeFactor(steps[i].AmpFactor) * SafeFactor(steps[i].RedFactor) * SafeShieldMult(steps[i].ShieldMultFactor);
                        if (Math.Abs(ar - 1.0) > 0.000001)
                        {
                            StepAttribution a = output[i];
                            a.ShapleyDelta = SanitizeFloat(a.ShapleyDelta + per);
                            output[i] = a;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Computes exact post-armor counterfactual damage contribution for a single step (e.g., Gem_C_Talc flat bonus),
        /// preserving all downstream multipliers and armor mitigation without overkill distortion.
        /// </summary>
        public static float ComputePostArmorStepCounterfactual(
            float entryOriginal,
            float entryFlat,
            float entryAmp,
            float entryRed,
            float preDefense,
            float postArmor,
            IList<ProcessorStep> steps,
            int stepIndex)
        {
            if (steps == null || stepIndex < 0 || stepIndex >= steps.Count || postArmor <= 0.000001f || float.IsNaN(postArmor) || float.IsInfinity(postArmor)) return 0f;

            if (entryOriginal < 0f || float.IsNaN(entryOriginal) || float.IsInfinity(entryOriginal)) entryOriginal = 0f;
            if (float.IsNaN(entryFlat) || float.IsInfinity(entryFlat)) entryFlat = 0f;
            if (entryAmp < 0f || float.IsNaN(entryAmp) || float.IsInfinity(entryAmp)) entryAmp = 1f;
            if (entryRed < 0f || float.IsNaN(entryRed) || float.IsInfinity(entryRed)) entryRed = 1f;

            double sumFlats = 0.0;
            double rawProd = 1.0;
            double nonZeroRawProd = 1.0;
            int rawZeroCount = 0;
            double arProd = 1.0;
            double nonZeroArProd = 1.0;
            double smProd = 1.0;
            int arZeroCount = 0;

            for (int i = 0; i < steps.Count; i++)
            {
                ProcessorStep st = steps[i];
                double flat = IsFinite(st.FlatDelta) ? st.FlatDelta : 0.0;
                double raw = SafeFactor(st.RawFactor);
                double sm = SafeShieldMult(st.ShieldMultFactor);
                double ar = SafeFactor(st.AmpFactor) * SafeFactor(st.RedFactor) * sm;
                if (!IsFinite(ar) || ar < 0.0) ar = 1.0;

                sumFlats += flat;
                rawProd *= raw;
                arProd *= ar;
                smProd *= sm;
                if (raw <= 0.000001) rawZeroCount++;
                else nonZeroRawProd *= raw;
                if (ar <= 0.000001) arZeroCount++;
                else nonZeroArProd *= ar;
            }

            double entryMult = (double)entryAmp * (double)entryRed;
            double bothInner = Math.Max(0.0, (double)entryOriginal * rawProd + (double)entryFlat + sumFlats);
            double modelPre = bothInner * (entryMult * arProd);

            ProcessorStep target = steps[stepIndex];
            double tFlat = IsFinite(target.FlatDelta) ? target.FlatDelta : 0.0;
            double tRaw = SafeFactor(target.RawFactor);
            double tAr = SafeFactor(target.AmpFactor) * SafeFactor(target.RedFactor) * SafeShieldMult(target.ShieldMultFactor);
            if (!IsFinite(tAr) || tAr < 0.0) tAr = 1.0;

            double otherRawProd = tRaw <= 0.000001 ? (rawZeroCount == 1 ? nonZeroRawProd : 0.0) : (rawProd / tRaw);
            double otherArProd = tAr <= 0.000001 ? (arZeroCount == 1 ? nonZeroArProd : 0.0) : (arProd / tAr);
            double withoutInner = Math.Max(0.0, (double)entryOriginal * otherRawProd + (double)entryFlat + sumFlats - tFlat);
            double withoutPre = withoutInner * (entryMult * otherArProd);

            double effectivePreDenom = (double)preDefense * smProd;
            double scale = effectivePreDenom > 0.000001 ? ((double)postArmor / effectivePreDenom) : (modelPre > 0.000001 ? ((double)postArmor / modelPre) : 1.0);
            return SanitizeFloat((modelPre - withoutPre) * scale);
        }

        private static void EnsureScratch(int count)
        {
            if (_rawLogScratch == null || _rawLogScratch.Length < count)
            {
                int next = Math.Max(16, count);
                _rawLogScratch = new double[next];
                _arLogScratch = new double[next];
            }
        }

        private static double SafeFactor(float value)
        {
            double d = value;
            return IsFinite(d) && d >= 0.0 ? d : 1.0;
        }

        private static double SafeShieldMult(float value)
        {
            double d = value;
            return IsFinite(d) && d > 0.0001 ? d : 1.0;
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        private static float SanitizeFloat(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return 0f;
            return (float)v;
        }
    }
}
