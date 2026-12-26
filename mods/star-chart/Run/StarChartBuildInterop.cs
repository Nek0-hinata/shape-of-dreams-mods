using System;
using ShapeOfDreamsStarChart.Core;

namespace ShapeOfDreamsStarChart.Run
{
    /// <summary>
    /// Public zero-dependency reflection interop hook so sibling mods (e.g., DreamMeter's
    /// "Copy Build Report") can optionally append StarChart SC1-R / SC1-L build codes
    /// when both mods are installed.
    /// </summary>
    public static class StarChartBuildInterop
    {
        public static bool IsAvailable
        {
            get { return ShapeOfDreamsStarChart.Instance != null; }
        }

        public static bool TryExportCurrentRunCode(out string code)
        {
            code = string.Empty;
            try
            {
                RunSnapshotData snap = MidRunBuildInspector.CaptureLocalRunSnapshot();
                if (snap == null || string.IsNullOrEmpty(snap.HeroKey)) return false;
                code = BuildCodeCodec.EncodeRunSnapshot(snap);
                return !string.IsNullOrEmpty(code);
            }
            catch
            {
                code = string.Empty;
                return false;
            }
        }

        public static bool TryExportCurrentLobbyCode(out string code)
        {
            code = string.Empty;
            try
            {
                ShapeOfDreamsStarChart mod = ShapeOfDreamsStarChart.Instance;
                if (mod == null || mod.Lobby == null) return false;
                LobbyPresetData preset = mod.Lobby.CaptureCurrentLobbyPreset(string.Empty, false);
                if (preset == null || string.IsNullOrEmpty(preset.HeroKey)) return false;
                code = BuildCodeCodec.EncodeLobbyPreset(preset, false);
                return !string.IsNullOrEmpty(code);
            }
            catch
            {
                code = string.Empty;
                return false;
            }
        }
    }
}
