using System;
using System.Collections.Generic;
using UnityEngine;
using ShapeOfDreamsDreamSight.Core;

namespace ShapeOfDreamsDreamSight.Vfx
{
    /// <summary>
    /// Tier-2 runtime MaterialPropertyBlock fallback used when all 4 executable VariantDef slots
    /// (id0..id3) are already occupied by vanilla/third-party mods. Never creates or destroys Materials.
    /// </summary>
    internal sealed class VfxRuntimeFallbackApplier
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private readonly HashSet<Type> _overflowTypes = new HashSet<Type>();
        private readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        private int _appliedCount;

        public int OverflowTypeCount { get { return _overflowTypes.Count; } }
        public int AppliedCount { get { return _appliedCount; } }

        public void MarkTypeOverflow(Type actorType)
        {
            if (actorType != null) _overflowTypes.Add(actorType);
        }

        public bool IsMarkedOverflow(Type actorType)
        {
            return actorType != null && _overflowTypes.Contains(actorType);
        }

        public void Clear()
        {
            _overflowTypes.Clear();
        }

        public void ApplyToInstance(GameObject root, VfxChannelDecision decision)
        {
            if (root == null) return;
            if (decision.Channel == VfxChannel.Protected) return;
            if (decision.Opacity >= VfxChannelPolicy.NoChangeThreshold && !decision.ApplyFriendlyTint) return;

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;

                if (decision.Opacity <= VfxChannelPolicy.InvisibleThreshold)
                {
                    renderer.enabled = false;
                    continue;
                }

                Material shared = renderer.sharedMaterial;
                if (shared == null) continue;

                string shaderName = shared.shader != null ? shared.shader.name : string.Empty;
                float effAlpha = VfxChannelPolicy.ComputePerceptualAlpha(decision.Opacity, shaderName);

                _mpb.Clear();
                renderer.GetPropertyBlock(_mpb);
                bool touched = false;

                if (shared.HasProperty(AlphaId))
                {
                    _mpb.SetFloat(AlphaId, shared.GetFloat(AlphaId) * effAlpha);
                    touched = true;
                }
                else if (shared.HasProperty(OpacityId))
                {
                    _mpb.SetFloat(OpacityId, shared.GetFloat(OpacityId) * effAlpha);
                    touched = true;
                }
                else if (shared.HasProperty(BaseColorId))
                {
                    Color c = shared.GetColor(BaseColorId);
                    c.a *= effAlpha;
                    if (decision.ApplyFriendlyTint && !decision.FriendlyTintTelegraphsOnly)
                    {
                        RgbColor s = VfxChannelPolicy.ShiftHuePreservingHdr(
                            new RgbColor(c.r, c.g, c.b, c.a), decision.FriendlyTintHue01, 0.85f, 0.92f);
                        c = new Color(s.R, s.G, s.B, s.A);
                    }
                    _mpb.SetColor(BaseColorId, c);
                    touched = true;
                }
                else if (shared.HasProperty(ColorId))
                {
                    Color c = shared.GetColor(ColorId);
                    c.a *= effAlpha;
                    _mpb.SetColor(ColorId, c);
                    touched = true;
                }

                if (shared.IsKeywordEnabled("_EMISSION") && shared.HasProperty(EmissionColorId))
                {
                    Color em = shared.GetColor(EmissionColorId);
                    float keepA = em.a;
                    em *= VfxChannelPolicy.ComputeEmissionMultiplier(effAlpha, decision.HdrSuppression);
                    em.a = keepA;
                    _mpb.SetColor(EmissionColorId, em);
                    touched = true;
                }

                if (touched)
                {
                    renderer.SetPropertyBlock(_mpb);
                    _appliedCount++;
                }
            }
        }
    }
}
