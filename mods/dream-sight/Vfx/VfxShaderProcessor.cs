using System;
using System.Collections.Generic;
using UnityEngine;
using ShapeOfDreamsDreamSight.Core;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamSight.Vfx
{
    /// <summary>
    /// Applies calibrated SoD shader opacity fading, perceptual HDR bloom exponents,
    /// opaque alpha-clip cutoff erosion, Friend-vs-Foe AoE cool tinting, Enemy telegraph
    /// high-contrast colorblind palettes, and Pickup_BaseExpOrb visual de-escalation to
    /// prefab variant copies without touching shared project assets.
    /// </summary>
    internal static class VfxShaderProcessor
    {
        public const string VariantMarker = "(DreamSight)";

        private static readonly string[] TransparentAlphaProperties = new string[]
        {
            "_Alpha",
            "Vector1_2C5A3101",
            "Vector1_ba2f839299ad461eb6b76fbb90d387aa",
            "_Opacity",
            "_FinalOpacityPower",
            "_ColorFactor",
            "_Multiplier"
        };

        private static readonly string[] TintColorProperties = new string[]
        {
            "_BaseColor",
            "_Color",
            "_TintColor",
            "_MainColor",
            "_EmissionColor"
        };

        public static Action ProcessFriendlyVariant(
            UObject asset,
            float rawAlpha,
            float hdrSuppression,
            bool respectAuthoredFloor,
            bool applyFriendlyTint,
            bool tintTelegraphsOnly,
            float friendlyHue01,
            MaterialLifecycleVault vault)
        {
            GameObject prefab = asset as GameObject;
            if (prefab == null) return null;

            // Hard opt-out: never dim/tint authored gameplay-critical effects (Doomsday Meteor, Revive, Curses, etc.)
            if (prefab.GetComponent<IOtherPlayersTonedDownDisable>() != null) return null;

            float alpha = Mathf.Clamp01(rawAlpha);
            if (respectAuthoredFloor)
            {
                IOtherPlayersTonedDownLimit limit = prefab.GetComponent<IOtherPlayersTonedDownLimit>();
                if (limit != null)
                {
                    float floor = VfxChannelPolicy.MapVanillaReductionFloor((int)limit.maxReduction);
                    if (alpha < floor) alpha = floor;
                }
            }

            bool hasAlphaChange = alpha < VfxChannelPolicy.NoChangeThreshold;
            bool hasHdrChange = hdrSuppression < VfxChannelPolicy.NoChangeThreshold;
            if (!hasAlphaChange && !hasHdrChange && !applyFriendlyTint) return null;

            if (prefab.name.IndexOf(VariantMarker, StringComparison.Ordinal) >= 0) return null;
            prefab.name = prefab.name + VariantMarker;

            bool invisible = alpha <= VfxChannelPolicy.InvisibleThreshold;
            List<Material> created = new List<Material>();

            // Collect telegraph/ground-circle renderers so GroundTelegraphsOnly stays surgical
            HashSet<Renderer> telegraphRenderers = null;
            if (applyFriendlyTint && tintTelegraphsOnly)
            {
                telegraphRenderers = CollectGroundAndTelegraphRenderers(prefab);
            }

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;

                if (invisible)
                {
                    renderer.enabled = false;
                    continue;
                }

                bool shouldTintThisRenderer = applyFriendlyTint &&
                    (!tintTelegraphsOnly || (telegraphRenderers != null && telegraphRenderers.Contains(renderer)));

                Material[] materials = renderer.sharedMaterials;
                bool anyMaterial = false;
                bool anyFaded = false;

                for (int i = 0; i < materials.Length; i++)
                {
                    Material src = materials[i];
                    if (src == null) continue;
                    anyMaterial = true;

                    Material copy = UObject.Instantiate(src);
                    copy.hideFlags = HideFlags.DontSave;
                    created.Add(copy);
                    materials[i] = copy;

                    if (hasAlphaChange || hasHdrChange)
                    {
                        string shaderName = copy.shader != null ? copy.shader.name : string.Empty;
                        float effAlpha = VfxChannelPolicy.ComputePerceptualAlpha(alpha, shaderName);
                        bool faded = FadeMaterial(copy, alpha, effAlpha, hdrSuppression);
                        if (faded) anyFaded = true;
                    }

                    if (shouldTintThisRenderer)
                    {
                        RetintMaterialHue(copy, friendlyHue01, 0.85f, 0.92f);
                    }
                }

                renderer.sharedMaterials = materials;

                ParticleSystemRenderer psr = renderer as ParticleSystemRenderer;
                if (psr != null)
                {
                    ParticleSystem ps;
                    if (renderer.TryGetComponent<ParticleSystem>(out ps) && ps != null)
                    {
                        if (anyMaterial && !anyFaded && hasAlphaChange)
                        {
                            FadeParticleStartColor(ps, alpha);
                        }
                        if (shouldTintThisRenderer)
                        {
                            RetintParticleStartColor(ps, friendlyHue01, 0.85f, 0.95f);
                        }
                    }
                }
            }

            // Modulate FxPointLight intensityMultiplier (which otherwise overwrites Light.intensity every frame!)
            Light[] lights = prefab.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                Light light = lights[i];
                if (light == null) continue;

                FxPointLight point;
                bool hasPoint = light.TryGetComponent<FxPointLight>(out point) && point != null;
                if (hasPoint && point.animateIntensity)
                {
                    point.intensityMultiplier *= alpha;
                }
                else
                {
                    light.intensity *= alpha;
                }

                if (invisible)
                {
                    light.range = 0f;
                    if (hasPoint)
                    {
                        point.intensityMultiplier = 0f;
                        point.rangeMultiplier = 0f;
                    }
                }
                else if (applyFriendlyTint && !tintTelegraphsOnly)
                {
                    light.color = ShiftColorHue(light.color, friendlyHue01, 0.85f, 0.95f);
                }
            }

            if (invisible)
            {
                FxPointLight[] allPoints = prefab.GetComponentsInChildren<FxPointLight>(true);
                for (int i = 0; i < allPoints.Length; i++)
                {
                    if (allPoints[i] == null) continue;
                    allPoints[i].intensityMultiplier = 0f;
                    allPoints[i].rangeMultiplier = 0f;
                }
            }

            FxEntityColor[] entityColors = prefab.GetComponentsInChildren<FxEntityColor>(true);
            for (int i = 0; i < entityColors.Length; i++)
            {
                if (entityColors[i] == null) continue;
                entityColors[i].emission *= alpha;
            }

            if (created.Count == 0) return null;
            return delegate
            {
                if (vault != null) vault.Retire(created);
            };
        }

        public static Action ProcessEnemyTelegraphVariant(
            UObject asset,
            bool enhanceTelegraphs,
            float borderBoost,
            ColorblindPalette palette,
            bool allowNonTelegraphDim,
            float nonTelegraphOpacity,
            MaterialLifecycleVault vault)
        {
            GameObject prefab = asset as GameObject;
            if (prefab == null) return null;
            if (prefab.name.IndexOf(VariantMarker, StringComparison.Ordinal) >= 0) return null;

            ArcTelegraphController[] arcs = prefab.GetComponentsInChildren<ArcTelegraphController>(true);
            BoxTelegraphController[] boxes = prefab.GetComponentsInChildren<BoxTelegraphController>(true);
            FxCastTelegraph[] casts = prefab.GetComponentsInChildren<FxCastTelegraph>(true);
            bool hasTelegraph = (arcs != null && arcs.Length > 0) ||
                                (boxes != null && boxes.Length > 0) ||
                                (casts != null && casts.Length > 0);

            if (!hasTelegraph && (!allowNonTelegraphDim || nonTelegraphOpacity >= VfxChannelPolicy.NoChangeThreshold))
            {
                return null;
            }

            prefab.name = prefab.name + VariantMarker;
            List<Material> created = new List<Material>();
            RgbColor dangerRgb = VfxChannelPolicy.GetEnemyDangerColor(palette);
            Color dangerUnity = new Color(dangerRgb.R, dangerRgb.G, dangerRgb.B, 1f);
            float dangerHue, dangerSat, dangerVal;
            Color.RGBToHSV(dangerUnity, out dangerHue, out dangerSat, out dangerVal);
            bool recolorPalette = palette != ColorblindPalette.ClassicCrimson;

            if (enhanceTelegraphs && hasTelegraph)
            {
                if (arcs != null)
                {
                    for (int i = 0; i < arcs.Length; i++)
                    {
                        ArcTelegraphController arc = arcs[i];
                        if (arc == null) continue;
                        EnhanceTelegraphRenderer(arc.fillBorder, borderBoost, recolorPalette, dangerHue, created);
                        EnhanceTelegraphRenderer(arc.maxBorder, borderBoost, recolorPalette, dangerHue, created);
                        EnhanceTelegraphRenderer(arc.fillArea, borderBoost * 0.45f, recolorPalette, dangerHue, created);
                    }
                }

                if (boxes != null)
                {
                    for (int i = 0; i < boxes.Length; i++)
                    {
                        BoxTelegraphController box = boxes[i];
                        if (box == null) continue;
                        EnhanceSpriteArray(box.outers, borderBoost, recolorPalette, dangerUnity);
                        EnhanceSpriteArray(box.reds, borderBoost * 0.7f, recolorPalette, dangerUnity);
                        EnhanceSpriteArray(box.inners, borderBoost * 0.35f, recolorPalette, dangerUnity);
                    }
                }
            }
            else if (!hasTelegraph && allowNonTelegraphDim && nonTelegraphOpacity < VfxChannelPolicy.NoChangeThreshold)
            {
                // Optional non-telegraph enemy clutter dim (strictly floored at 0.35 in config)
                float safeAlpha = Mathf.Clamp(nonTelegraphOpacity, 0.35f, 1f);
                Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    Renderer renderer = renderers[r];
                    if (renderer == null) continue;
                    Material[] mats = renderer.sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] == null) continue;
                        Material copy = UObject.Instantiate(mats[m]);
                        copy.hideFlags = HideFlags.DontSave;
                        created.Add(copy);
                        mats[m] = copy;
                        string shaderName = copy.shader != null ? copy.shader.name : string.Empty;
                        float effAlpha = VfxChannelPolicy.ComputePerceptualAlpha(safeAlpha, shaderName);
                        FadeMaterial(copy, safeAlpha, effAlpha, safeAlpha);
                    }
                    renderer.sharedMaterials = mats;
                }
            }

            if (created.Count == 0) return null;
            return delegate
            {
                if (vault != null) vault.Retire(created);
            };
        }

        public static Action ProcessExpOrbVariant(
            UObject asset,
            float visualScale,
            float opacity,
            ExpOrbTintStyle tintStyle,
            MaterialLifecycleVault vault)
        {
            GameObject prefab = asset as GameObject;
            if (prefab == null) return null;
            if (prefab.name.IndexOf(VariantMarker, StringComparison.Ordinal) >= 0) return null;

            prefab.name = prefab.name + VariantMarker;
            List<Material> created = new List<Material>();

            PickupInstance pickup = prefab.GetComponent<PickupInstance>();
            GameObject visualRoot = (pickup != null && pickup.mainEffect != null) ? pickup.mainEffect : prefab;

            ApplyExpOrbVisualPass(visualRoot, visualScale, opacity, tintStyle, created);

            if (created.Count == 0) return null;
            return delegate
            {
                if (vault != null) vault.Retire(created);
            };
        }

        public static void ApplyExpOrbVisualPass(
            GameObject visualRoot,
            float visualScale,
            float opacity,
            ExpOrbTintStyle tintStyle,
            List<Material> createdBucket)
        {
            if (visualRoot == null) return;

            // Scale ONLY visual child (mainEffect), never root PickupInstance physics/pickupRange
            float s = Mathf.Clamp(visualScale, 0.35f, 1.0f);
            if (s < 0.999f)
            {
                visualRoot.transform.localScale = visualRoot.transform.localScale * s;
            }

            float alpha = Mathf.Clamp(opacity, 0.15f, 1.0f);
            bool doHue = tintStyle != ExpOrbTintStyle.Off;
            float targetHue = tintStyle == ExpOrbTintStyle.SoftGold ? 0.13f : 0.52f;
            float satMult = tintStyle == ExpOrbTintStyle.SoftGold ? 0.65f : 0.55f;

            Renderer[] renderers = visualRoot.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;
                Material[] mats = renderer.sharedMaterials;
                bool anyFaded = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    Material copy = UObject.Instantiate(mats[i]);
                    copy.hideFlags = HideFlags.DontSave;
                    if (createdBucket != null) createdBucket.Add(copy);
                    mats[i] = copy;

                    if (alpha < VfxChannelPolicy.NoChangeThreshold)
                    {
                        string shaderName = copy.shader != null ? copy.shader.name : string.Empty;
                        float eff = VfxChannelPolicy.ComputePerceptualAlpha(alpha, shaderName);
                        if (FadeMaterial(copy, alpha, eff, alpha)) anyFaded = true;
                    }
                    if (doHue)
                    {
                        RetintMaterialHue(copy, targetHue, satMult, 0.90f);
                    }
                }
                renderer.sharedMaterials = mats;

                ParticleSystem ps;
                if (renderer.TryGetComponent<ParticleSystem>(out ps) && ps != null)
                {
                    if (!anyFaded && alpha < VfxChannelPolicy.NoChangeThreshold)
                    {
                        FadeParticleStartColor(ps, alpha);
                    }
                    if (doHue)
                    {
                        RetintParticleStartColor(ps, targetHue, satMult, 0.92f);
                    }
                }
            }

            Light[] lights = visualRoot.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] == null) continue;
                lights[i].intensity *= alpha * 0.6f;
                if (doHue) lights[i].color = ShiftColorHue(lights[i].color, targetHue, satMult, 0.90f);
            }
        }

        private static HashSet<Renderer> CollectGroundAndTelegraphRenderers(GameObject prefab)
        {
            HashSet<Renderer> set = new HashSet<Renderer>();

            ArcTelegraphController[] arcs = prefab.GetComponentsInChildren<ArcTelegraphController>(true);
            for (int i = 0; i < arcs.Length; i++)
            {
                if (arcs[i] == null) continue;
                if (arcs[i].fillArea != null) set.Add(arcs[i].fillArea);
                if (arcs[i].fillBorder != null) set.Add(arcs[i].fillBorder);
                if (arcs[i].maxBorder != null) set.Add(arcs[i].maxBorder);
                if (arcs[i].whiteBorder != null) set.Add(arcs[i].whiteBorder);
            }

            BoxTelegraphController[] boxes = prefab.GetComponentsInChildren<BoxTelegraphController>(true);
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i] == null) continue;
                AddSpriteRenderers(set, boxes[i].inners);
                AddSpriteRenderers(set, boxes[i].outers);
                AddSpriteRenderers(set, boxes[i].reds);
                AddSpriteRenderers(set, boxes[i].whites);
            }

            FxCastTelegraph[] castTelegraphs = prefab.GetComponentsInChildren<FxCastTelegraph>(true);
            for (int i = 0; i < castTelegraphs.Length; i++)
            {
                if (castTelegraphs[i] == null) continue;
                Renderer[] rs = castTelegraphs[i].GetComponentsInChildren<Renderer>(true);
                for (int j = 0; j < rs.Length; j++)
                {
                    if (rs[j] != null) set.Add(rs[j]);
                }
            }

            // Heuristic for ground AoE circle/ring/telegraph child renderers inside player AoE prefabs
            Renderer[] all = prefab.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Renderer r = all[i];
                if (r == null) continue;
                string n = r.gameObject.name;
                if (LooksLikeGroundIndicatorName(n))
                {
                    set.Add(r);
                }
            }

            return set;
        }

        private static bool LooksLikeGroundIndicatorName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("Telegraph", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Indicator", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("GroundCircle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Circle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("AreaRing", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Decal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Range", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void AddSpriteRenderers(HashSet<Renderer> set, SpriteRenderer[] sprites)
        {
            if (sprites == null) return;
            for (int i = 0; i < sprites.Length; i++)
            {
                if (sprites[i] != null) set.Add(sprites[i]);
            }
        }

        private static void EnhanceTelegraphRenderer(
            Renderer renderer,
            float borderBoost,
            bool recolorPalette,
            float dangerHue01,
            List<Material> created)
        {
            if (renderer == null) return;
            Material[] mats = renderer.sharedMaterials;
            bool modified = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                Material copy = UObject.Instantiate(mats[i]);
                copy.hideFlags = HideFlags.DontSave;
                created.Add(copy);
                mats[i] = copy;
                modified = true;

                if (recolorPalette)
                {
                    RetintMaterialHue(copy, dangerHue01, 1.08f, 1.05f);
                }
                if (borderBoost > 0.001f)
                {
                    BoostColorAlpha(copy, "_BaseColor", borderBoost);
                    BoostColorAlpha(copy, "_Color", borderBoost);
                    if (copy.HasProperty("_Alpha"))
                    {
                        copy.SetFloat("_Alpha", Mathf.Clamp01(copy.GetFloat("_Alpha") * (1f + borderBoost)));
                    }
                }
            }
            if (modified) renderer.sharedMaterials = mats;
        }

        private static void EnhanceSpriteArray(SpriteRenderer[] sprites, float boost, bool recolor, Color targetColor)
        {
            if (sprites == null) return;
            for (int i = 0; i < sprites.Length; i++)
            {
                SpriteRenderer sr = sprites[i];
                if (sr == null) continue;
                Color c = sr.color;
                if (recolor)
                {
                    c = new Color(targetColor.r, targetColor.g, targetColor.b, c.a);
                }
                if (boost > 0.001f)
                {
                    c.a = Mathf.Clamp01(c.a * (1f + boost));
                }
                sr.color = c;
            }
        }

        public static bool FadeMaterial(Material material, float rawAlpha, float effectiveAlpha, float hdrSuppression)
        {
            if (material == null) return false;

            // 1. Dew/Dew Entity solid prop opacity (_CMOpacity)
            if (material.HasProperty("_CMOpacity"))
            {
                material.SetFloat("_CMOpacity", material.GetFloat("_CMOpacity") * effectiveAlpha);
                return true;
            }

            // 2. Opaque surfaces (_Surface == 0)
            if (material.HasProperty("_Surface") && Mathf.Abs(material.GetFloat("_Surface")) < 0.1f)
            {
                if (IsAlphaClipped(material) && material.HasProperty("_Cutoff"))
                {
                    float cutoff = material.GetFloat("_Cutoff");
                    float eroded = VfxChannelPolicy.ComputeOpaqueErodedCutoff(cutoff, rawAlpha);
                    material.SetFloat("_Cutoff", eroded);
                    return true;
                }

                float emitMult = VfxChannelPolicy.ComputeEmissionMultiplier(effectiveAlpha, hdrSuppression);
                return ScaleColorRgb(material, "_EmissionColor", emitMult);
            }

            // 3. Transparent surfaces: scale _Cutoff down with alpha so clipped bullets don't vanish early
            if (material.HasProperty("_Cutoff"))
            {
                float c = material.GetFloat("_Cutoff");
                material.SetFloat("_Cutoff", VfxChannelPolicy.ComputeTransparentScaledCutoff(c, effectiveAlpha));
            }

            // Scale HDR emission down cleanly under bloom/tonemapping
            if (material.IsKeywordEnabled("_EMISSION"))
            {
                float emitMult = VfxChannelPolicy.ComputeEmissionMultiplier(effectiveAlpha, hdrSuppression);
                ScaleColorRgb(material, "_EmissionColor", emitMult);
            }

            // Verified SoD 9-property opacity cascade
            if (ScaleFloatProperty(material, "_Alpha", effectiveAlpha)) return true;
            if (ScaleFloatProperty(material, "Vector1_2C5A3101", effectiveAlpha)) return true;
            if (ScaleFloatProperty(material, "Vector1_ba2f839299ad461eb6b76fbb90d387aa", effectiveAlpha)) return true;
            if (ScaleFloatProperty(material, "_Opacity", effectiveAlpha)) return true;
            if (ScaleColorAlpha(material, "_BaseColor", effectiveAlpha)) return true;
            if (ScaleColorAlpha(material, "_Color", effectiveAlpha)) return true;
            if (ScaleFloatProperty(material, "_FinalOpacityPower", effectiveAlpha)) return true;
            if (ScaleFloatProperty(material, "_ColorFactor", effectiveAlpha)) return true;
            if (ScaleFloatProperty(material, "_Multiplier", effectiveAlpha)) return true;

            return false;
        }

        private static bool IsAlphaClipped(Material material)
        {
            if (material.HasProperty("_AlphaClip") && material.GetFloat("_AlphaClip") > 0.5f) return true;
            if (material.IsKeywordEnabled("_ALPHATEST_ON")) return true;
            return VfxChannelPolicy.IsAlphaClippedQueue(material.renderQueue);
        }

        private static void RetintMaterialHue(Material material, float targetHue01, float satMult, float valMult)
        {
            for (int i = 0; i < TintColorProperties.Length; i++)
            {
                string prop = TintColorProperties[i];
                if (!material.HasProperty(prop)) continue;
                if (prop == "_EmissionColor" && !material.IsKeywordEnabled("_EMISSION")) continue;
                Color c = material.GetColor(prop);
                material.SetColor(prop, ShiftColorHue(c, targetHue01, satMult, valMult));
            }
        }

        private static Color ShiftColorHue(Color c, float targetHue01, float satMult, float valMult)
        {
            RgbColor shifted = VfxChannelPolicy.ShiftHuePreservingHdr(
                new RgbColor(c.r, c.g, c.b, c.a), targetHue01, satMult, valMult);
            return new Color(shifted.R, shifted.G, shifted.B, shifted.A);
        }

        private static void FadeParticleStartColor(ParticleSystem ps, float alpha)
        {
            ParticleSystem.MainModule main = ps.main;
            ParticleSystem.MinMaxGradient sc = main.startColor;
            switch (sc.mode)
            {
                case ParticleSystemGradientMode.Color:
                    sc.color = MultiplyAlpha(sc.color, alpha);
                    break;
                case ParticleSystemGradientMode.TwoColors:
                    sc.colorMin = MultiplyAlpha(sc.colorMin, alpha);
                    sc.colorMax = MultiplyAlpha(sc.colorMax, alpha);
                    break;
                case ParticleSystemGradientMode.Gradient:
                case ParticleSystemGradientMode.RandomColor:
                    sc.gradient = MultiplyGradientAlpha(sc.gradient, alpha);
                    break;
                case ParticleSystemGradientMode.TwoGradients:
                    sc.gradientMin = MultiplyGradientAlpha(sc.gradientMin, alpha);
                    sc.gradientMax = MultiplyGradientAlpha(sc.gradientMax, alpha);
                    break;
            }
            main.startColor = sc;
        }

        private static void RetintParticleStartColor(ParticleSystem ps, float hue01, float satMult, float valMult)
        {
            ParticleSystem.MainModule main = ps.main;
            ParticleSystem.MinMaxGradient sc = main.startColor;
            switch (sc.mode)
            {
                case ParticleSystemGradientMode.Color:
                    sc.color = ShiftColorHue(sc.color, hue01, satMult, valMult);
                    break;
                case ParticleSystemGradientMode.TwoColors:
                    sc.colorMin = ShiftColorHue(sc.colorMin, hue01, satMult, valMult);
                    sc.colorMax = ShiftColorHue(sc.colorMax, hue01, satMult, valMult);
                    break;
                case ParticleSystemGradientMode.Gradient:
                case ParticleSystemGradientMode.RandomColor:
                    sc.gradient = ShiftGradientHue(sc.gradient, hue01, satMult, valMult);
                    break;
                case ParticleSystemGradientMode.TwoGradients:
                    sc.gradientMin = ShiftGradientHue(sc.gradientMin, hue01, satMult, valMult);
                    sc.gradientMax = ShiftGradientHue(sc.gradientMax, hue01, satMult, valMult);
                    break;
            }
            main.startColor = sc;
        }

        private static Color MultiplyAlpha(Color c, float alpha)
        {
            c.a *= alpha;
            return c;
        }

        private static Gradient MultiplyGradientAlpha(Gradient src, float alpha)
        {
            if (src == null) return null;
            GradientAlphaKey[] aKeys = src.alphaKeys;
            if (aKeys != null)
            {
                for (int i = 0; i < aKeys.Length; i++) aKeys[i].alpha *= alpha;
            }
            Gradient g = new Gradient();
            g.mode = src.mode;
            g.SetKeys(src.colorKeys, aKeys);
            return g;
        }

        private static Gradient ShiftGradientHue(Gradient src, float hue01, float satMult, float valMult)
        {
            if (src == null) return null;
            GradientColorKey[] cKeys = src.colorKeys;
            if (cKeys != null)
            {
                for (int i = 0; i < cKeys.Length; i++)
                {
                    cKeys[i].color = ShiftColorHue(cKeys[i].color, hue01, satMult, valMult);
                }
            }
            Gradient g = new Gradient();
            g.mode = src.mode;
            g.SetKeys(cKeys, src.alphaKeys);
            return g;
        }

        private static bool ScaleFloatProperty(Material mat, string prop, float mult)
        {
            if (!mat.HasProperty(prop)) return false;
            mat.SetFloat(prop, mat.GetFloat(prop) * mult);
            return true;
        }

        private static bool ScaleColorRgb(Material mat, string prop, float mult)
        {
            if (!mat.HasProperty(prop)) return false;
            Color c = mat.GetColor(prop);
            float keepA = c.a;
            c *= mult;
            c.a = keepA;
            mat.SetColor(prop, c);
            return true;
        }

        private static bool ScaleColorAlpha(Material mat, string prop, float mult)
        {
            if (!mat.HasProperty(prop)) return false;
            Color c = mat.GetColor(prop);
            c.a *= mult;
            mat.SetColor(prop, c);
            return true;
        }

        private static void BoostColorAlpha(Material mat, string prop, float boost)
        {
            if (!mat.HasProperty(prop)) return;
            Color c = mat.GetColor(prop);
            c.a = Mathf.Clamp01(c.a * (1f + boost));
            mat.SetColor(prop, c);
        }
    }
}
