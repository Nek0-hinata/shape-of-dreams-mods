using System;

namespace ShapeOfDreamsSaveManager
{
    internal enum RestoreMode { RebuildScene, DirectApply }

    internal static class RestoreModeRules
    {
        internal static string PrepareCommand(RestoreMode mode)
        {
            return mode == RestoreMode.DirectApply ? "prepare_direct" : "prepare";
        }

        internal static string CommitCommand(RestoreMode mode)
        {
            return mode == RestoreMode.DirectApply ? "apply_direct" : "clear";
        }

        internal static bool TryReadPrepare(string command, out RestoreMode mode)
        {
            mode = RestoreMode.RebuildScene;
            if (command == "prepare_direct") { mode = RestoreMode.DirectApply; return true; }
            return command == "prepare";
        }

        internal static bool PackageMatches(RestoreMode mode, object original, object current)
        {
            return original != null && current != null &&
                (mode == RestoreMode.DirectApply ? ReferenceEquals(original, current) : !ReferenceEquals(original, current));
        }
    }
}
