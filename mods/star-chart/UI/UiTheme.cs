using System;
using UnityEngine;
using ShapeOfDreamsStarChart.Core;

namespace ShapeOfDreamsStarChart.UI
{
    internal static class UiTheme
    {
        // Astral / Starlight Dark Cosmic Theme
        public static readonly Color Backdrop = new Color32(6, 9, 18, 188);
        public static readonly Color WindowBg = new Color32(13, 17, 29, 246);
        public static readonly Color HeaderBg = new Color32(19, 25, 42, 255);
        public static readonly Color PanelBg = new Color32(18, 23, 38, 242);
        public static readonly Color CardBg = new Color32(25, 32, 52, 238);
        public static readonly Color CardHover = new Color32(34, 44, 70, 245);
        public static readonly Color CardSelected = new Color32(40, 56, 88, 252);
        public static readonly Color InputBg = new Color32(11, 15, 26, 252);
        public static readonly Color OverlayBg = new Color32(12, 16, 28, 212);

        public static readonly Color BorderSubtle = new Color32(66, 84, 124, 145);
        public static readonly Color BorderBright = new Color32(124, 168, 240, 210);
        public static readonly Color BorderGold = new Color32(236, 194, 104, 220);

        public static readonly Color AccentGold = new Color32(244, 204, 114, 255);
        public static readonly Color AccentCyan = new Color32(116, 214, 255, 255);
        public static readonly Color AccentViolet = new Color32(182, 148, 255, 255);
        public static readonly Color Emerald = new Color32(94, 224, 156, 255);
        public static readonly Color Amber = new Color32(246, 182, 76, 255);
        public static readonly Color Orange = new Color32(242, 134, 72, 255);
        public static readonly Color Crimson = new Color32(238, 96, 108, 255);
        public static readonly Color Slate = new Color32(146, 162, 192, 255);

        public static readonly Color TextPrimary = new Color32(238, 243, 252, 255);
        public static readonly Color TextSecondary = new Color32(180, 194, 220, 255);
        public static readonly Color TextMuted = new Color32(124, 140, 170, 255);

        public static readonly Color PrimaryFill = new Color32(52, 118, 206, 255);
        public static readonly Color PrimaryHover = new Color32(68, 138, 232, 255);
        public static readonly Color SecondaryFill = new Color32(30, 40, 64, 245);
        public static readonly Color SecondaryHover = new Color32(44, 58, 92, 252);
        public static readonly Color DangerFill = new Color32(150, 46, 58, 245);
        public static readonly Color DangerHover = new Color32(186, 58, 74, 255);
        public static readonly Color DisabledFill = new Color32(24, 28, 40, 190);

        public static Color GetStarColor(StarCategory cat)
        {
            try
            {
                Color c = Dew.GetStarCategoryColor((StarType)(int)cat);
                return Color.Lerp(c, Color.white, 0.25f);
            }
            catch
            {
            }
            switch (cat)
            {
                case StarCategory.Destruction: return new Color32(244, 112, 112, 255);
                case StarCategory.Life: return new Color32(106, 226, 154, 255);
                case StarCategory.Imagination: return new Color32(114, 196, 255, 255);
                default: return AccentViolet;
            }
        }

        public static Color GetDiffStatusColor(ImportDiffStatus status)
        {
            switch (status)
            {
                case ImportDiffStatus.Ready: return Emerald;
                case ImportDiffStatus.Downgraded: return AccentCyan;
                case ImportDiffStatus.SkippedLocked: return Amber;
                case ImportDiffStatus.SkippedSlotCap: return Amber;
                case ImportDiffStatus.SkippedIncompatible: return Orange;
                case ImportDiffStatus.SkippedGuestOnly: return Slate;
                case ImportDiffStatus.SkippedLimboOrRule: return Slate;
                case ImportDiffStatus.SkippedUnknown: return Crimson;
                case ImportDiffStatus.BlockedFatal: return Crimson;
                default: return TextSecondary;
            }
        }

        public static string GetDiffBadgeTag(ImportDiffStatus status)
        {
            switch (status)
            {
                case ImportDiffStatus.Ready: return "OK";
                case ImportDiffStatus.Downgraded: return "Lv";
                case ImportDiffStatus.SkippedLocked: return "LOCK";
                case ImportDiffStatus.SkippedSlotCap: return "SLOT";
                case ImportDiffStatus.SkippedIncompatible: return "INCOMPAT";
                case ImportDiffStatus.SkippedGuestOnly: return "HOST";
                case ImportDiffStatus.SkippedLimboOrRule: return "RULE";
                case ImportDiffStatus.SkippedUnknown: return "?";
                case ImportDiffStatus.BlockedFatal: return "BLOCK";
                default: return "-";
            }
        }
    }
}
