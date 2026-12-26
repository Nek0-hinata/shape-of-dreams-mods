using UnityEngine;
using ShapeOfDreamsDreamSight.Core;

namespace ShapeOfDreamsDreamSight.UI
{
    /// <summary>
    /// Dream-Prism nocturnal UI theme harmonized with Shape of Dreams, DreamMeter, and Dreamtrace.
    /// </summary>
    internal static class UiTheme
    {
        public static readonly Color Backdrop = new Color(0.015f, 0.022f, 0.036f, 0.62f);
        public static readonly Color Surface = new Color(0.042f, 0.058f, 0.084f, 0.96f);
        public static readonly Color SurfaceRaised = new Color(0.085f, 0.118f, 0.162f, 0.98f);
        public static readonly Color SurfaceCard = new Color(0.060f, 0.082f, 0.116f, 0.95f);
        public static readonly Color SurfaceHover = new Color(0.135f, 0.195f, 0.255f, 1.00f);
        public static readonly Color SurfaceSelected = new Color(0.105f, 0.365f, 0.445f, 1.00f);
        public static readonly Color Border = new Color(0.32f, 0.56f, 0.68f, 0.46f);
        public static readonly Color Divider = new Color(0.55f, 0.78f, 0.90f, 0.14f);

        public static readonly Color TextPrimary = new Color(0.95f, 0.97f, 0.99f, 1.00f);
        public static readonly Color TextMuted = new Color(0.62f, 0.72f, 0.80f, 1.00f);
        public static readonly Color AccentCyan = new Color(0.24f, 0.84f, 0.92f, 1.00f);
        public static readonly Color AccentGold = new Color(1.00f, 0.82f, 0.34f, 1.00f);
        public static readonly Color AccentEmerald = new Color(0.36f, 0.92f, 0.62f, 1.00f);
        public static readonly Color AccentViolet = new Color(0.76f, 0.48f, 1.00f, 1.00f);
        public static readonly Color AccentAmber = new Color(1.00f, 0.68f, 0.20f, 1.00f);
        public static readonly Color AccentCrimson = new Color(1.00f, 0.28f, 0.36f, 1.00f);

        // Crisis severity pill backgrounds & borders
        public static readonly Color P0Bg = new Color(0.36f, 0.05f, 0.10f, 0.92f);
        public static readonly Color P0Border = new Color(1.00f, 0.28f, 0.38f, 0.95f);
        public static readonly Color P1Bg = new Color(0.24f, 0.08f, 0.30f, 0.90f);
        public static readonly Color P1Border = new Color(0.84f, 0.45f, 1.00f, 0.92f);
        public static readonly Color P2Bg = new Color(0.30f, 0.18f, 0.04f, 0.88f);
        public static readonly Color P2Border = new Color(1.00f, 0.72f, 0.22f, 0.90f);
        public static readonly Color P3Bg = new Color(0.08f, 0.18f, 0.24f, 0.86f);
        public static readonly Color P3Border = new Color(0.30f, 0.82f, 0.92f, 0.85f);

        // OSP state colors
        public static readonly Color OspArmed = new Color(0.26f, 0.92f, 0.88f, 0.96f);
        public static readonly Color OspBelow = new Color(0.95f, 0.72f, 0.24f, 0.92f);
        public static readonly Color OspGrace = new Color(1.00f, 0.96f, 0.45f, 1.00f);
        public static readonly Color OspSpent = new Color(0.55f, 0.60f, 0.66f, 0.78f);
        public static readonly Color OspBlocked = new Color(1.00f, 0.22f, 0.30f, 1.00f);
        public static readonly Color OspUnknown = new Color(0.58f, 0.68f, 0.78f, 0.82f);

        // Button / Slider colors
        public static readonly Color ButtonBg = new Color(0.10f, 0.14f, 0.20f, 0.96f);
        public static readonly Color ButtonHover = new Color(0.16f, 0.23f, 0.32f, 1.00f);
        public static readonly Color ButtonActive = new Color(0.12f, 0.42f, 0.50f, 1.00f);
        public static readonly Color DangerBg = new Color(0.36f, 0.10f, 0.14f, 0.96f);
        public static readonly Color DangerHover = new Color(0.52f, 0.14f, 0.20f, 1.00f);
        public static readonly Color TrackBg = new Color(1f, 1f, 1f, 0.12f);

        public static Color ToUnityColor(RgbColor c)
        {
            return new Color(c.R, c.G, c.B, c.A);
        }

        public static Color GetOspColor(OspState state)
        {
            switch (state)
            {
                case OspState.Armed: return OspArmed;
                case OspState.BelowThreshold: return OspBelow;
                case OspState.ActiveGrace: return OspGrace;
                case OspState.BlockedByCurse: return OspBlocked;
                case OspState.UnknownUntilRift: return OspUnknown;
                default: return OspSpent;
            }
        }
    }
}
