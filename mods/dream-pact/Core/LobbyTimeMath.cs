using System;
using System.Globalization;

namespace ShapeOfDreamsDreamPact.Core
{
    public static class LobbyTimeMath
    {
        public const int MinAllowedPlayers = 2;
        public const int MaxAllowedPlayers = 4;
        public const long MaxReasonableElapsedSeconds = 86400L * 7L; // 7 days sanity ceiling

        public static int ClampMaxPlayers(int requested)
        {
            if (requested < MinAllowedPlayers) return MinAllowedPlayers;
            if (requested > MaxAllowedPlayers) return MaxAllowedPlayers;
            return requested;
        }

        public static long ComputeAccurateStartUnixTimestamp(long nowUnixSeconds, float elapsedGameTimeSeconds)
        {
            if (nowUnixSeconds <= 0L) return 0L;
            if (float.IsNaN(elapsedGameTimeSeconds) || float.IsInfinity(elapsedGameTimeSeconds) || elapsedGameTimeSeconds < 0f)
            {
                return nowUnixSeconds;
            }
            long elapsed = (long)Math.Floor(elapsedGameTimeSeconds);
            if (elapsed > MaxReasonableElapsedSeconds)
            {
                elapsed = MaxReasonableElapsedSeconds;
            }
            long start = nowUnixSeconds - elapsed;
            return start > 0L ? start : nowUnixSeconds;
        }

        public static long ComputeSafeElapsedSeconds(long nowUnixSeconds, long gameStartTimestamp)
        {
            if (nowUnixSeconds <= 0L || gameStartTimestamp <= 0L) return 0L;
            long diff = nowUnixSeconds - gameStartTimestamp;
            if (diff < 0L) return 0L;
            if (diff > MaxReasonableElapsedSeconds) return MaxReasonableElapsedSeconds;
            return diff;
        }

        public static string FormatElapsedShort(long elapsedSeconds)
        {
            if (elapsedSeconds < 0L) elapsedSeconds = 0L;
            long hours = elapsedSeconds / 3600L;
            long mins = (elapsedSeconds % 3600L) / 60L;
            long secs = elapsedSeconds % 60L;
            if (hours > 0L)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}h {1:00}m", hours, mins);
            }
            if (mins > 0L)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}m {1:00}s", mins, secs);
            }
            return string.Format(CultureInfo.InvariantCulture, "{0}s", secs);
        }
    }
}
