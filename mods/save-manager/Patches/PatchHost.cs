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
        internal readonly bool IsActiveModeOnly;
        internal readonly Type[] PatchTypes;
        internal bool IsInstalled;
        internal bool IsHealthy;
        internal string ErrorSummary = "";

        internal CapabilityStatus(string key, bool isActiveModeOnly, params Type[] patchTypes)
        {
            Key = key;
            IsActiveModeOnly = isActiveModeOnly;
            PatchTypes = patchTypes ?? new Type[0];
            IsHealthy = true;
        }
    }

    // Never calls harmony.PatchAll(): splits Passive (read-only/UI) and Active Recovery (mutating) into isolated Harmony instances.
    internal sealed class PatchHost : IDisposable
    {
        private readonly Harmony _passiveHarmony;
        private readonly Harmony _activeHarmony;
        private readonly List<CapabilityStatus> _capabilities = new List<CapabilityStatus>();
        private bool _passiveInstalled;
        private bool _activeInstalled;

        internal PatchHost(string harmonyId)
        {
            _passiveHarmony = new Harmony(harmonyId);
            _activeHarmony = new Harmony(harmonyId + ".activerecovery");

            // Passive capabilities (always active; 100% read-only / local UI -> isAlteringGameplay = false)
            _capabilities.Add(new CapabilityStatus(
                "cap.stagecheckpoint",
                false,
                typeof(StageEntryCheckpointPatch),
                typeof(RoomLoadedCapturePatch),
                typeof(RunStartedCapturePatch)));
            _capabilities.Add(new CapabilityStatus(
                "cap.menuintegration",
                false,
                typeof(EscMenuStartPatch),
                typeof(TitleMenuStartPatch)));

            // Active Recovery capabilities (patched ONLY when EnableActiveRecovery == true -> isAlteringGameplay = true)
            _capabilities.Add(new CapabilityStatus(
                "cap.sessionrecovery",
                true,
                typeof(DewNetworkManagerStartPatch),
                typeof(RecoveryApplyCompletionPatch),
                typeof(RecoveryOfficialSaveGuard),
                typeof(RecoveryOfficialMidRunGuard)));
            _capabilities.Add(new CapabilityStatus(
                "cap.wiperecovery",
                true,
                typeof(WipeGameOverGuardPatch)));
        }

        internal IList<CapabilityStatus> Capabilities
        {
            get { return _capabilities; }
        }

        internal bool IsActiveRecoveryPatched
        {
            get { return _activeInstalled; }
        }

        internal int InstallPassive()
        {
            if (_passiveInstalled) return 0;
            _passiveInstalled = true;
            return InstallSubset(_passiveHarmony, false);
        }

        internal int SetActiveRecoveryPatched(bool enabled)
        {
            if (enabled)
            {
                if (_activeInstalled) return 0;
                _activeInstalled = true;
                return InstallSubset(_activeHarmony, true);
            }

            if (_activeInstalled)
            {
                try
                {
                    _activeHarmony.UnpatchAll(_activeHarmony.Id);
                }
                catch
                {
                }
                _activeInstalled = false;
            }

            for (int i = 0; i < _capabilities.Count; i++)
            {
                CapabilityStatus cap = _capabilities[i];
                if (!cap.IsActiveModeOnly) continue;
                cap.IsInstalled = false;
                cap.IsHealthy = true;
                cap.ErrorSummary = "";
            }
            return 0;
        }

        internal int InstallAll()
        {
            return InstallPassive() + SetActiveRecoveryPatched(true);
        }

        private int InstallSubset(Harmony targetHarmony, bool activeModeOnly)
        {
            int failedCapabilities = 0;
            for (int i = 0; i < _capabilities.Count; i++)
            {
                CapabilityStatus cap = _capabilities[i];
                if (cap.IsActiveModeOnly != activeModeOnly) continue;

                bool allOk = true;
                List<string> errors = new List<string>();
                for (int j = 0; j < cap.PatchTypes.Length; j++)
                {
                    Type patchType = cap.PatchTypes[j];
                    try
                    {
                        targetHarmony.CreateClassProcessor(patchType).Patch();
                    }
                    catch (Exception ex)
                    {
                        allOk = false;
                        errors.Add(patchType.Name + ": " + ex.Message);
                        Debug.LogWarning("[Dreamtrace] Patch skipped (" + patchType.Name + "): " + ex.Message);
                    }
                }
                cap.IsInstalled = true;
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
                _activeHarmony.UnpatchAll(_activeHarmony.Id);
            }
            catch
            {
            }
            try
            {
                _passiveHarmony.UnpatchAll(_passiveHarmony.Id);
            }
            catch
            {
            }
            _activeInstalled = false;
            _passiveInstalled = false;
        }
    }
}
