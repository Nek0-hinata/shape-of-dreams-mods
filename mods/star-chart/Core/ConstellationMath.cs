using System;
using System.Collections.Generic;

namespace ShapeOfDreamsStarChart.Core
{
    /// <summary>
    /// Pure Constellation rule calculations matching Shape of Dreams v1.4.2 mechanics.
    /// </summary>
    public static class ConstellationMath
    {
        public static float GetCrossSlotStrength(StarCategory slotCategory, StarCategory starCategory)
        {
            if (slotCategory == starCategory) return 1f;
            if (slotCategory == StarCategory.Flexible || starCategory == StarCategory.Flexible) return 1f;
            return 0.5f;
        }

        public static bool IsCrossSlotPenalized(StarCategory slotCategory, StarCategory starCategory)
        {
            return GetCrossSlotStrength(slotCategory, starCategory) < 0.99f;
        }

        /// <summary>
        /// When resuming a Continue save, Hero.loadout resets skill indices to -1 and restores
        /// StarEffects directly on Hero.Status.
        /// </summary>
        public static bool IsRestoredLoadout(int skillQ, int skillR, int skillTrait, int skillMovement)
        {
            return skillQ == -1 && skillR == -1 && skillTrait == -1 && skillMovement == -1;
        }

        public static int ClampDisplayLevel(int level, int maxStarLevel)
        {
            int maxLv = maxStarLevel < 1 ? 1 : maxStarLevel;
            if (level < 1) return 1;
            if (level > maxLv) return maxLv;
            return level;
        }

        public static List<int> ComputeAvailableSlotIndices(int defaultCount, int maxCount, IList<int> addedUnlockIndices)
        {
            List<int> result = new List<int>();
            if (maxCount <= 0) return result;
            HashSet<int> extra = new HashSet<int>();
            if (addedUnlockIndices != null)
            {
                for (int i = 0; i < addedUnlockIndices.Count; i++)
                {
                    extra.Add(addedUnlockIndices[i]);
                }
            }
            for (int i = 0; i < maxCount; i++)
            {
                if (i < defaultCount || extra.Contains(i))
                {
                    result.Add(i);
                }
            }
            return result;
        }
    }
}
