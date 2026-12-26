using System;
using System.Collections.Generic;

namespace ShapeOfDreamsDreamSight.Core
{
    public enum ThreatPointerKind
    {
        BossImmunityPillar = 0,
        SanctificationTether = 1,
        MirageElite = 2
    }

    public struct ThreatPointerInput
    {
        public int EntityId;
        public ThreatPointerKind Kind;
        public string Label;
        public float ViewportX;
        public float ViewportY;
        public float ViewportZ;
        public float DistanceMeters;
    }

    public struct OffscreenPointerResult
    {
        public int EntityId;
        public ThreatPointerKind Kind;
        public string Label;
        public float ScreenX;
        public float ScreenY;
        public float AngleDegrees;
        public float DistanceMeters;
    }

    /// <summary>
    /// Pure-C# off-screen viewport projection, behind-camera inversion, inset clamping,
    /// and priority sorting for Boss Immunity Pillars and Sanctification/Mirage threats.
    /// </summary>
    public static class OffscreenPointerMath
    {
        public const float OnscreenMin = 0.06f;
        public const float OnscreenMax = 0.94f;

        public static bool IsBossImmunityPillarType(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return false;
            if (string.Equals(typeName, "Mon_LavaLand_InfernusPillar", StringComparison.Ordinal) ||
                string.Equals(typeName, "Mon_Despair_AzurakRoarPillar", StringComparison.Ordinal) ||
                string.Equals(typeName, "Mon_Despair_AzurakRollPillar", StringComparison.Ordinal) ||
                string.Equals(typeName, "Mon_Sky_StarSeed", StringComparison.Ordinal) ||
                string.Equals(typeName, "Mon_Special_BossPolaris_Monster_CursedDive_Stone", StringComparison.Ordinal))
            {
                return true;
            }
            return false;
        }

        public static bool IsFallbackBossMechanicSummon(string typeName, bool inActiveBossRoom)
        {
            if (!inActiveBossRoom || string.IsNullOrEmpty(typeName)) return false;
            if (!typeName.StartsWith("Mon_", StringComparison.Ordinal)) return false;
            return typeName.IndexOf("Pillar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   typeName.IndexOf("Crystal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   typeName.IndexOf("Totem", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   typeName.IndexOf("CursedDive_Stone", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool TryProjectToEdge(
            ThreatPointerInput input,
            float screenWidth,
            float screenHeight,
            float edgePaddingPx,
            out OffscreenPointerResult result)
        {
            result = new OffscreenPointerResult();
            if (screenWidth <= 1f || screenHeight <= 1f) return false;

            float vx = input.ViewportX;
            float vy = input.ViewportY;
            float vz = input.ViewportZ;

            // Already visibly inside the screen interior -> no off-screen arrow needed.
            if (vz > 0f && vx >= OnscreenMin && vx <= OnscreenMax && vy >= OnscreenMin && vy <= OnscreenMax)
            {
                return false;
            }

            // Direction vector from screen center (0.5, 0.5)
            float dx = vx - 0.5f;
            float dy = vy - 0.5f;
            if (vz < 0f)
            {
                dx = -dx;
                dy = -dy;
            }

            if (Math.Abs(dx) < 0.0001f && Math.Abs(dy) < 0.0001f)
            {
                dy = -1f;
            }

            float halfW = Math.Max(16f, (screenWidth * 0.5f) - edgePaddingPx);
            float halfH = Math.Max(16f, (screenHeight * 0.5f) - edgePaddingPx);

            // Convert normalized viewport delta to screen-pixel direction vector
            float px = dx * screenWidth;
            float py = dy * screenHeight;

            float scaleX = Math.Abs(px) > 0.0001f ? (halfW / Math.Abs(px)) : float.MaxValue;
            float scaleY = Math.Abs(py) > 0.0001f ? (halfH / Math.Abs(py)) : float.MaxValue;
            float scale = Math.Min(scaleX, scaleY);

            float clampedX = (screenWidth * 0.5f) + px * scale;
            float clampedY = (screenHeight * 0.5f) + py * scale;
            float angleDeg = (float)(Math.Atan2(py, px) * (180.0 / Math.PI));

            result.EntityId = input.EntityId;
            result.Kind = input.Kind;
            result.Label = input.Label ?? string.Empty;
            result.ScreenX = clampedX;
            result.ScreenY = clampedY;
            result.AngleDegrees = angleDeg;
            result.DistanceMeters = input.DistanceMeters;
            return true;
        }

        public static void SelectAndProject(
            IList<ThreatPointerInput> inputs,
            float screenWidth,
            float screenHeight,
            float edgePaddingPx,
            int maxPointers,
            List<OffscreenPointerResult> output)
        {
            if (output == null) return;
            output.Clear();
            if (inputs == null || inputs.Count == 0 || maxPointers <= 0) return;

            for (int i = 0; i < inputs.Count; i++)
            {
                OffscreenPointerResult r;
                if (TryProjectToEdge(inputs[i], screenWidth, screenHeight, edgePaddingPx, out r))
                {
                    output.Add(r);
                }
            }

            output.Sort(CompareResult);
            if (output.Count > maxPointers)
            {
                output.RemoveRange(maxPointers, output.Count - maxPointers);
            }
        }

        private static int CompareResult(OffscreenPointerResult a, OffscreenPointerResult b)
        {
            int c = ((int)a.Kind).CompareTo((int)b.Kind);
            if (c != 0) return c;
            return a.DistanceMeters.CompareTo(b.DistanceMeters);
        }
    }
}
