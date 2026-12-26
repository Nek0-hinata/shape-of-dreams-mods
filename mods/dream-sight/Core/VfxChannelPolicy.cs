using System;
using System.Collections.Generic;

namespace ShapeOfDreamsDreamSight.Core
{
    public enum VfxChannel
    {
        Protected = 0,
        Self = 1,
        Ally = 2,
        Enemy = 3,
        NeutralPickup = 4
    }

    public struct RgbColor
    {
        public float R;
        public float G;
        public float B;
        public float A;

        public RgbColor(float r, float g, float b, float a)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }
    }

    public struct VfxClassificationInput
    {
        public bool IsAbilityInstance;
        public bool IsExpOrbPickup;
        public bool IsTelegraphOrDangerIndicator;
        public bool ImplementsTonedDownDisable;
        public bool HasAuthoredOtherPlayerLimit;
        public float AuthoredOtherPlayerFloorAlpha;
        public bool HasHumanOwner;
        public bool OwnerIsViewer;
        public bool ViewerHasDarkUrgeFriendlyFire;
        public bool OwnerHasDarkUrgeFriendlyFire;
    }

    public struct VfxChannelDecision
    {
        public VfxChannel Channel;
        public float Opacity;
        public float HdrSuppression;
        public float VisualScale;
        public bool ApplyFriendlyTint;
        public bool FriendlyTintTelegraphsOnly;
        public float FriendlyTintHue01;
        public bool ApplyEnemyTelegraphBoost;
        public float EnemyBorderBoost;
        public RgbColor EnemyAccentColor;
        public bool ApplyExpOrbDeescalation;
        public float ExpOrbHue01;
        public float ExpOrbSaturationMult;
        public bool ShouldStripVanillaOtherPlayerVariant;
        public bool NeedsVariantSlot;
        public bool UseRuntimeFallback;
    }

    public static class VfxChannelPolicy
    {
        public const float NoChangeThreshold = 0.999f;
        public const float InvisibleThreshold = 0.001f;
        public const float ThinnedCutoffExponent = 0.60f;
        public const float ThinnedEmissionExponent = 0.00f;
        public const int MaxExecutableVariantSlots = 4;

        private static readonly Dictionary<string, float> ShaderExponents =
            new Dictionary<string, float>(StringComparer.Ordinal)
            {
                { "Shader Graphs/Fx_Shoot&Hit_Particle_add", 1.60f },
                { "Shader Graphs/Fx_Hit&Slash_add_SG", 1.60f },
                { "Dew/Dew Entity", 1.60f }
            };

        public static float MapVanillaReductionFloor(int reduceOtherPlayerEffectsStrengthValue)
        {
            // Matches Dew.Core ReduceOtherPlayerEffectsStrength: Low=0, Medium=1, High=2, VeryHigh=3, Hide=4
            switch (reduceOtherPlayerEffectsStrengthValue)
            {
                case 0: return 1.00f;
                case 1: return 0.70f;
                case 2: return 0.45f;
                case 3: return 0.25f;
                default: return 0.00f;
            }
        }

        public static VfxChannel Classify(VfxClassificationInput input)
        {
            if (input.ImplementsTonedDownDisable)
            {
                return VfxChannel.Protected;
            }

            if (input.IsExpOrbPickup)
            {
                return VfxChannel.NeutralPickup;
            }

            if (!input.IsAbilityInstance && !input.IsTelegraphOrDangerIndicator)
            {
                return VfxChannel.Protected;
            }

            if (input.HasHumanOwner)
            {
                if (input.OwnerIsViewer)
                {
                    return VfxChannel.Self;
                }

                // When Dark Urge enables friendly fire on either viewer or caster,
                // ally attacks become lethal hazards and MUST NOT be dimmed or tinted safe!
                if (input.ViewerHasDarkUrgeFriendlyFire || input.OwnerHasDarkUrgeFriendlyFire)
                {
                    return VfxChannel.Protected;
                }

                return VfxChannel.Ally;
            }

            return VfxChannel.Enemy;
        }

        public static VfxChannelDecision Evaluate(
            VfxClassificationInput input,
            DreamSightConfig config,
            int existingFilledVariantSlots,
            bool hasVanillaOtherPlayerVariant)
        {
            VfxChannelDecision d = new VfxChannelDecision();
            d.Channel = Classify(input);
            d.Opacity = 1f;
            d.HdrSuppression = 1f;
            d.VisualScale = 1f;
            d.EnemyAccentColor = GetEnemyDangerColor(config == null ? ColorblindPalette.ClassicCrimson : config.DangerPalette);

            if (config == null || !config.EnableVfxClarity || config.CompatCrisisPerfOnly)
            {
                return d;
            }

            if (d.Channel == VfxChannel.Protected)
            {
                return d;
            }

            if (d.Channel == VfxChannel.Self)
            {
                d.Opacity = Clamp01(config.SelfVfxOpacity);
                d.HdrSuppression = Clamp01(config.SelfHdrSuppression);
                if (config.FriendlyAoETintScope == FriendlyTintScope.GroundTelegraphsOnly)
                {
                    d.ApplyFriendlyTint = true;
                    d.FriendlyTintTelegraphsOnly = true;
                    d.FriendlyTintHue01 = (config.FriendlyAoEHueDegrees % 360f) / 360f;
                }
                else if (config.FriendlyAoETintScope == FriendlyTintScope.AllAllySkillVfx)
                {
                    // Keep self spells recognizable while still tinting self ground telegraphs cool.
                    d.ApplyFriendlyTint = true;
                    d.FriendlyTintTelegraphsOnly = true;
                    d.FriendlyTintHue01 = (config.FriendlyAoEHueDegrees % 360f) / 360f;
                }

                bool hasVisualChange = d.Opacity < NoChangeThreshold || d.HdrSuppression < NoChangeThreshold || d.ApplyFriendlyTint;
                AssignSlotPolicy(ref d, hasVisualChange, existingFilledVariantSlots, false);
                return d;
            }

            if (d.Channel == VfxChannel.Ally)
            {
                float alpha = Clamp01(config.AllyVfxOpacity);
                if (input.HasAuthoredOtherPlayerLimit)
                {
                    if (alpha < input.AuthoredOtherPlayerFloorAlpha)
                    {
                        alpha = input.AuthoredOtherPlayerFloorAlpha;
                    }
                }
                d.Opacity = alpha;
                d.HdrSuppression = Clamp01(config.AllyHdrSuppression);
                if (config.FriendlyAoETintScope != FriendlyTintScope.Off)
                {
                    d.ApplyFriendlyTint = true;
                    d.FriendlyTintTelegraphsOnly = (config.FriendlyAoETintScope == FriendlyTintScope.GroundTelegraphsOnly);
                    d.FriendlyTintHue01 = (config.FriendlyAoEHueDegrees % 360f) / 360f;
                }

                bool stripVanilla = config.OverrideVanillaOtherPlayerDimming && hasVanillaOtherPlayerVariant;
                d.ShouldStripVanillaOtherPlayerVariant = stripVanilla;

                bool hasVisualChange = d.Opacity < NoChangeThreshold || d.HdrSuppression < NoChangeThreshold || d.ApplyFriendlyTint;
                AssignSlotPolicy(ref d, hasVisualChange, existingFilledVariantSlots, stripVanilla);
                return d;
            }

            if (d.Channel == VfxChannel.Enemy)
            {
                // Hard invariant: Enemy telegraphs are NEVER dimmed.
                if (config.EnhanceEnemyTelegraphs)
                {
                    d.ApplyEnemyTelegraphBoost = true;
                    d.EnemyBorderBoost = Clamp(config.EnemyTelegraphBorderBoost, 0f, 0.50f);
                }
                if (config.AllowEnemyNonTelegraphDim && !input.IsTelegraphOrDangerIndicator)
                {
                    d.Opacity = Clamp(config.EnemyNonTelegraphOpacity, 0.35f, 1f);
                }

                bool hasVisualChange = d.ApplyEnemyTelegraphBoost || d.Opacity < NoChangeThreshold;
                AssignSlotPolicy(ref d, hasVisualChange, existingFilledVariantSlots, false);
                return d;
            }

            if (d.Channel == VfxChannel.NeutralPickup && config.DeescalateExpOrbs)
            {
                d.ApplyExpOrbDeescalation = true;
                d.VisualScale = Clamp(config.ExpOrbVisualScale, 0.35f, 1f);
                d.Opacity = Clamp(config.ExpOrbOpacity, 0.15f, 1f);
                if (config.ExpOrbTint == ExpOrbTintStyle.PaleTeal)
                {
                    d.ExpOrbHue01 = 0.52f;
                    d.ExpOrbSaturationMult = 0.55f;
                }
                else if (config.ExpOrbTint == ExpOrbTintStyle.SoftGold)
                {
                    d.ExpOrbHue01 = 0.13f;
                    d.ExpOrbSaturationMult = 0.65f;
                }
                else
                {
                    d.ExpOrbHue01 = -1f;
                    d.ExpOrbSaturationMult = 0.70f;
                }

                AssignSlotPolicy(ref d, true, existingFilledVariantSlots, false);
                return d;
            }

            return d;
        }

        private static void AssignSlotPolicy(ref VfxChannelDecision d, bool hasVisualChange, int existingFilled, bool willStripOne)
        {
            if (!hasVisualChange)
            {
                d.NeedsVariantSlot = false;
                d.UseRuntimeFallback = false;
                return;
            }

            int effectiveFilled = willStripOne && existingFilled > 0 ? existingFilled - 1 : existingFilled;
            if (effectiveFilled < MaxExecutableVariantSlots)
            {
                d.NeedsVariantSlot = true;
                d.UseRuntimeFallback = false;
            }
            else
            {
                d.NeedsVariantSlot = false;
                d.UseRuntimeFallback = true;
            }
        }

        public static float GetShaderExponent(string shaderName)
        {
            if (string.IsNullOrEmpty(shaderName)) return 1.0f;
            float k;
            if (ShaderExponents.TryGetValue(shaderName, out k)) return k;
            if (shaderName.IndexOf("_add", StringComparison.OrdinalIgnoreCase) >= 0) return 1.45f;
            return 1.0f;
        }

        public static float ComputePerceptualAlpha(float rawAlpha, string shaderName)
        {
            float a = Clamp01(rawAlpha);
            if (a <= InvisibleThreshold) return 0f;
            if (a >= NoChangeThreshold) return 1f;
            float k = GetShaderExponent(shaderName);
            return (float)Math.Pow(a, k);
        }

        public static float ComputeOpaqueErodedCutoff(float authoredCutoff, float rawAlpha)
        {
            float c = Clamp01(authoredCutoff);
            float a = Clamp01(rawAlpha);
            float factor = 1f - (float)Math.Pow(a, ThinnedCutoffExponent);
            return Clamp01(c + (1f - c) * factor);
        }

        public static float ComputeTransparentScaledCutoff(float authoredCutoff, float effectiveAlpha)
        {
            return Clamp01(authoredCutoff * Clamp01(effectiveAlpha));
        }

        public static float ComputeEmissionMultiplier(float effectiveAlpha, float hdrSuppression)
        {
            return Clamp01(effectiveAlpha) * Clamp01(hdrSuppression);
        }

        public static bool IsAlphaClippedQueue(int renderQueue)
        {
            return renderQueue >= 2450 && renderQueue < 2500;
        }

        public static RgbColor GetEnemyDangerColor(ColorblindPalette palette)
        {
            switch (palette)
            {
                case ColorblindPalette.HighVisAmber:
                    return new RgbColor(1.00f, 0.67f, 0.05f, 1f);
                case ColorblindPalette.ProtanDeutanSafe:
                    return new RgbColor(1.00f, 0.31f, 0.85f, 1f);
                case ColorblindPalette.TritanopiaSafe:
                    return new RgbColor(1.00f, 0.16f, 0.31f, 1f);
                default:
                    return new RgbColor(1.00f, 0.16f, 0.24f, 1f);
            }
        }

        public static RgbColor GetFriendlyPaletteColor(ColorblindPalette palette, float customHueDegrees)
        {
            switch (palette)
            {
                case ColorblindPalette.ProtanDeutanSafe:
                    return new RgbColor(0.00f, 0.90f, 1.00f, 1f);
                case ColorblindPalette.TritanopiaSafe:
                    return new RgbColor(0.13f, 1.00f, 0.75f, 1f);
                default:
                    return FromHsv((customHueDegrees % 360f) / 360f, 0.78f, 0.96f, 1f);
            }
        }

        public static void ToHsv(RgbColor c, out float h, out float s, out float v)
        {
            float max = Math.Max(c.R, Math.Max(c.G, c.B));
            float min = Math.Min(c.R, Math.Min(c.G, c.B));
            float delta = max - min;

            v = max;
            s = max <= 0.0001f ? 0f : (delta / max);
            if (delta <= 0.0001f)
            {
                h = 0f;
                return;
            }

            if (max == c.R)
            {
                h = ((c.G - c.B) / delta) % 6f;
            }
            else if (max == c.G)
            {
                h = ((c.B - c.R) / delta) + 2f;
            }
            else
            {
                h = ((c.R - c.G) / delta) + 4f;
            }
            h /= 6f;
            if (h < 0f) h += 1f;
        }

        public static RgbColor FromHsv(float h, float s, float v, float a)
        {
            float hh = h - (float)Math.Floor(h);
            float sat = Clamp01(s);
            float val = v < 0f ? 0f : v; // Preserve HDR > 1 values cleanly!

            float c = val * sat;
            float sector = hh * 6f;
            float x = c * (1f - Math.Abs((sector % 2f) - 1f));
            float m = val - c;

            float r, g, b;
            if (sector < 1f) { r = c; g = x; b = 0f; }
            else if (sector < 2f) { r = x; g = c; b = 0f; }
            else if (sector < 3f) { r = 0f; g = c; b = x; }
            else if (sector < 4f) { r = 0f; g = x; b = c; }
            else if (sector < 5f) { r = x; g = 0f; b = c; }
            else { r = c; g = 0f; b = x; }

            return new RgbColor(r + m, g + m, b + m, a);
        }

        public static RgbColor ShiftHuePreservingHdr(RgbColor source, float targetHue01, float saturationMult, float valueMult)
        {
            float h, s, v;
            ToHsv(source, out h, out s, out v);
            float newS = Clamp01((s < 0.25f ? 0.55f : s) * saturationMult);
            float newV = v * valueMult;
            return FromHsv(targetHue01, newS, newV, source.A);
        }

        public static float ComputeRelativeLuminance(RgbColor c)
        {
            return 0.2126f * Clamp01(c.R) + 0.7152f * Clamp01(c.G) + 0.0722f * Clamp01(c.B);
        }

        public static float ComputeColorDistanceRgb(RgbColor a, RgbColor b)
        {
            float dr = a.R - b.R;
            float dg = a.G - b.G;
            float db = a.B - b.B;
            return (float)Math.Sqrt(dr * dr + dg * dg + db * db);
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        private static float Clamp(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
