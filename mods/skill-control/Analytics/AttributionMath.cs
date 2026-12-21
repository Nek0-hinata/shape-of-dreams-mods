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
    /// Exact, order-independent attribution engine for DamageData processor pipelines:
    ///   D_pre = max(0, entryOriginal + sum(F_j)) * prod(M_i)
    ///   D_eff = D_pre * resolveRatio   (NO arbitrary upper clamp — negative armor works!)
    ///
    /// Computes two complementary metrics:
    ///   1. CounterfactualDelta: exact damage lost/gained if this single processor were removed.
    ///   2. ShapleyDelta: exact additive partition via log-weight Shapley allocation so that
    ///      sum(ShapleyDelta) == D_eff - entryOriginal * resolveRatio under ANY permutation.
    /// </summary>
    public static class AttributionMath
    {
        public static void Compute(
            float entryOriginal,
            float preDefense,
            float effectiveDamage,
            IList<ProcessorStep> steps,
            StepAttribution[] output)
        {
            if (steps == null || output == null || steps.Count == 0)
            {
                return;
            }
            int count = steps.Count;
            if (output.Length < count)
            {
                throw new ArgumentException("Output array is shorter than step count.");
            }

            if (entryOriginal < 0f || float.IsNaN(entryOriginal) || float.IsInfinity(entryOriginal))
            {
                entryOriginal = 0f;
            }
            if (preDefense < 0f || float.IsNaN(preDefense) || float.IsInfinity(preDefense))
            {
                preDefense = 0f;
            }
            if (effectiveDamage < 0f || float.IsNaN(effectiveDamage) || float.IsInfinity(effectiveDamage))
            {
                effectiveDamage = 0f;
            }

            float resolveRatio = preDefense > 0.000001f ? effectiveDamage / preDefense : 0f;

            double sumFlats = 0.0;
            double totalMult = 1.0;
            int zeroCount = 0;
            int multCount = 0;

            for (int i = 0; i < count; i++)
            {
                ProcessorStep s = steps[i];
                double flat = IsFinite(s.FlatDelta) ? s.FlatDelta : 0.0;
                double m = ComputeSafeMultiplier(s);
                sumFlats += flat;
                totalMult *= m;
                if (m <= 0.000001)
                {
                    zeroCount++;
                }
                if (Math.Abs(m - 1.0) > 0.000001)
                {
                    multCount++;
                }
            }

            double afterFlatPre = Math.Max(0.0, entryOriginal + sumFlats);
            double flatTotalDeltaPre = afterFlatPre - entryOriginal;
            double flatGainResolved = flatTotalDeltaPre * resolveRatio;
            double multGainResolved = (afterFlatPre * totalMult - afterFlatPre) * resolveRatio;

            double[] logWeights = new double[count];
            double sumLogWeights = 0.0;
            if (zeroCount == 0)
            {
                for (int i = 0; i < count; i++)
                {
                    double m = ComputeSafeMultiplier(steps[i]);
                    double w = Math.Log(m);
                    logWeights[i] = w;
                    sumLogWeights += w;
                }
            }

            double rawShapleyMultSum = 0.0;
            for (int i = 0; i < count; i++)
            {
                ProcessorStep s = steps[i];
                double flat = IsFinite(s.FlatDelta) ? s.FlatDelta : 0.0;
                double m = ComputeSafeMultiplier(s);

                // 1. Counterfactual removal impact.
                double cfFlat = flat * totalMult * resolveRatio;
                double cfMult;
                if (m <= 0.000001)
                {
                    // Removing a zeroing step restores the damage (assuming no other zeroing step).
                    double otherMult = 1.0;
                    for (int j = 0; j < count; j++)
                    {
                        if (j != i) otherMult *= ComputeSafeMultiplier(steps[j]);
                    }
                    cfMult = -afterFlatPre * otherMult * resolveRatio;
                }
                else
                {
                    cfMult = effectiveDamage * (1.0 - 1.0 / m);
                }

                // 2. Order-independent Shapley additive partition.
                double shFlat = 0.0;
                if (Math.Abs(sumFlats) > 0.000001)
                {
                    shFlat = flatGainResolved * (flat / sumFlats);
                }

                double shMult = 0.0;
                if (zeroCount > 0)
                {
                    if (m <= 0.000001)
                    {
                        shMult = (-afterFlatPre * resolveRatio) / zeroCount;
                    }
                }
                else if (multCount > 0)
                {
                    if (Math.Abs(sumLogWeights) > 0.0001)
                    {
                        shMult = multGainResolved * (logWeights[i] / sumLogWeights);
                    }
                    else
                    {
                        // Multipliers cancel to ~1.0 (e.g., x2.0 and x0.5): allocate symmetrically around 0.
                        shMult = afterFlatPre * resolveRatio * logWeights[i];
                    }
                }
                rawShapleyMultSum += shMult;

                StepAttribution attr = new StepAttribution();
                attr.CounterfactualDelta = SanitizeFloat(cfFlat + cfMult);
                attr.ShapleyDelta = SanitizeFloat(shFlat + shMult);
                attr.EffectiveMultiplier = SanitizeFloat(m);
                output[i] = attr;
            }

            // Re-center tiny cancellation residual across active multiplicative steps so sum is exact.
            if (zeroCount == 0 && multCount > 0)
            {
                double residual = multGainResolved - rawShapleyMultSum;
                if (Math.Abs(residual) > 0.000001)
                {
                    double perStep = residual / multCount;
                    for (int i = 0; i < count; i++)
                    {
                        double m = ComputeSafeMultiplier(steps[i]);
                        if (Math.Abs(m - 1.0) > 0.000001)
                        {
                            StepAttribution a = output[i];
                            a.ShapleyDelta = SanitizeFloat(a.ShapleyDelta + perStep);
                            output[i] = a;
                        }
                    }
                }
            }
        }

        private static double ComputeSafeMultiplier(ProcessorStep s)
        {
            double raw = IsFinite(s.RawFactor) && s.RawFactor >= 0f ? s.RawFactor : 1.0;
            double amp = IsFinite(s.AmpFactor) && s.AmpFactor >= 0f ? s.AmpFactor : 1.0;
            double red = IsFinite(s.RedFactor) && s.RedFactor >= 0f ? s.RedFactor : 1.0;
            double m = raw * amp * red;
            if (double.IsNaN(m) || double.IsInfinity(m) || m < 0.0)
            {
                return 1.0;
            }
            return m;
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        private static float SanitizeFloat(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v))
            {
                return 0f;
            }
            return (float)v;
        }
    }
}
