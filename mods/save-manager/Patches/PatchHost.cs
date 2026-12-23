using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ShapeOfDreamsSaveManager.Capture;
using ShapeOfDreamsSaveManager.Recovery;
using ShapeOfDreamsSaveManager.UI;

namespace ShapeOfDreamsSaveManager.Patches
{
    internal sealed class CapabilityStatus
    {
        internal readonly string Key;
        internal readonly Type[] PatchTypes;
        internal bool IsHealthy;
        internal string ErrorSummary = "";

        internal CapabilityStatus(string key, params Type[] patchTypes)
        {
            Key = key;
            PatchTypes = patchTypes ?? new Type[0];
        }
    }

    // Never calls harmony.PatchAll(): every capability isolates its own patch failures.
    internal sealed class PatchHost : IDisposable
    {
        private readonly Harmony _harmony;
        private readonly List<CapabilityStatus> _capabilities = new List<CapabilityStatus>();

        internal PatchHost(string harmonyId)
        {
            _harmony = new Harmony(harmonyId);
            _capabilities.Add(new CapabilityStatus(
                "cap.stagecheckpoint",
                typeof(StageEntryCheckpointPatch),
                typeof(RoomLoadedCapturePatch),
                typeof(RunStartedCapturePatch)));
            _capabilities.Add(new CapabilityStatus(
                "cap.sessionrecovery",
                typeof(DewNetworkManagerStartPatch),
                typeof(RecoveryApplyCompletionPatch),
                typeof(RecoveryOfficialSaveGuard),
                typeof(RecoveryOfficialMidRunGuard)));
            _capabilities.Add(new CapabilityStatus(
                "cap.menuintegration",
                typeof(EscMenuStartPatch),
                typeof(TitleMenuStartPatch)));
            _capabilities.Add(new CapabilityStatus(
                "cap.wiperecovery",
                typeof(WipeGameOverGuardPatch)));
        }

        internal IList<CapabilityStatus> Capabilities
        {
            get { return _capabilities; }
        }

        internal int InstallAll()
        {
            int failedCapabilities = 0;
            for (int i = 0; i < _capabilities.Count; i++)
            {
                CapabilityStatus cap = _capabilities[i];
                bool allOk = true;
                List<string> errors = new List<string>();
                for (int j = 0; j < cap.PatchTypes.Length; j++)
                {
                    Type patchType = cap.PatchTypes[j];
                    try
                    {
                        _harmony.CreateClassProcessor(patchType).Patch();
                    }
                    catch (Exception ex)
                    {
                        allOk = false;
                        errors.Add(patchType.Name + ": " + ex.Message);
                        Debug.LogWarning("[Dreamtrace] Patch skipped (" + patchType.Name + "): " + ex.Message);
                    }
                }
                cap.IsHealthy = allOk;
                cap.ErrorSummary = errors.Count == 0 ? "" : string.Join("; ", errors.ToArray());
                if (!allOk) failedCapabilities++;
            }
            return failedCapabilities;
        }

        public void Dispose()
        {
            try
            {
                _harmony.UnpatchAll(_harmony.Id);
            }
            catch
            {
            }
        }
    }
}
