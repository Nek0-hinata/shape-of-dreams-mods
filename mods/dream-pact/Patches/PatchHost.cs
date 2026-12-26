using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ShapeOfDreamsDreamPact.AntiCheat;
using ShapeOfDreamsDreamPact.Escort;
using ShapeOfDreamsDreamPact.Protection;

namespace ShapeOfDreamsDreamPact.Patches
{
    internal sealed class CapabilityStatus
    {
        internal readonly string Key;
        internal readonly Type[] PatchTypes;
        internal bool IsHealthy;
        internal string ErrorSummary = string.Empty;

        internal CapabilityStatus(string key, params Type[] patchTypes)
        {
            Key = key;
            PatchTypes = patchTypes ?? new Type[0];
        }
    }

    /// <summary>
    /// Capability-isolated Harmony patch host across 6 independent groups.
    /// NEVER calls harmony.PatchAll(); cleanly unpatches only its own Harmony ID on OnDestroy().
    /// </summary>
    internal sealed class PatchHost : IDisposable
    {
        private readonly Harmony _harmony;
        private readonly List<CapabilityStatus> _capabilities = new List<CapabilityStatus>();

        internal IList<CapabilityStatus> Capabilities
        {
            get { return _capabilities; }
        }

        internal PatchHost(string harmonyId)
        {
            _harmony = new Harmony(harmonyId);

            // G1: AntiCheat.Observe
            _capabilities.Add(new CapabilityStatus(
                "G1.AntiCheat.Observe",
                typeof(AcRunStartedPatch),
                typeof(AcHeroSpawnPatch),
                typeof(AcApplyGameDataScopePatch),
                typeof(AcCausalServerScopePatch),
                typeof(AcCorruptedChaosSlotPatch),
                typeof(AcGemQualityObservePatch),
                typeof(AcSkillLevelObservePatch)));

            // G2: AntiCheat.HostRpc
            _capabilities.Add(new CapabilityStatus(
                "G2.AntiCheat.HostRpc",
                typeof(AcLoadoutRpcPatch),
                typeof(AcDejavuRpcPatch),
                typeof(AcGiveCurrencyRpcPatch),
                typeof(AcEquipGemRpcPatch),
                typeof(AcCastRpcPatch),
                typeof(AcConsoleServerRpcPatch)));

            // G3: Protection.HostAntiYoink
            _capabilities.Add(new CapabilityStatus(
                "G3.Protection.HostAntiYoink",
                typeof(YoinkUnequipSkillPatch),
                typeof(YoinkUnequipGemPatch),
                typeof(YoinkStopHoldPatch),
                typeof(YoinkPingSharePatch),
                typeof(YoinkGroundDismantleGracePatch)));

            // G4: Protection.ClientGear
            _capabilities.Add(new CapabilityStatus(
                "G4.Protection.ClientGear",
                typeof(ClientLockConstraintPatch),
                typeof(ClientLockReplaceSkillPatch),
                typeof(ClientLockUnequipSkillPatch),
                typeof(ClientLockUnequipGemPatch),
                typeof(ClientLockMerchantSellPatch),
                typeof(ClientLockDestructiveShrinePatch),
                typeof(ClientShiftSwapSkillPatch),
                typeof(ClientSkillSlotPointerPatch),
                typeof(ClientGemSlotPointerPatch),
                typeof(ClientSkillHoverPatch),
                typeof(ClientSkillExitPatch),
                typeof(ClientGemHoverPatch),
                typeof(ClientGemExitPatch)));

            // G5: Escort.HostTactical
            _capabilities.Add(new CapabilityStatus(
                "G5.Escort.HostTactical",
                typeof(EscortJonasGuardDamagePatch),
                typeof(EscortMerchantInteractTrackPatch),
                typeof(EscortMerchantPurchaseTrackPatch),
                typeof(EscortMerchantRefreshTrackPatch)));

            // G6: UI.OverlaysAndLobby
            _capabilities.Add(new CapabilityStatus(
                "G6.UI.OverlaysAndLobby",
                typeof(LobbyStartSettingsCtorPatch),
                typeof(LobbyEosMaxPlayersPatch),
                typeof(LobbyCreateViewAwakePatch),
                typeof(LobbyCreateViewShowPatch),
                typeof(LobbyTimestampHostFixPatch),
                typeof(LobbyFindItemSetupPatch),
                typeof(MenuEscStartPatch),
                typeof(MenuTitleStartPatch),
                typeof(LockOverlayGemGroupPatch)));
        }

        internal int InstallAll()
        {
            int degraded = 0;
            for (int i = 0; i < _capabilities.Count; i++)
            {
                CapabilityStatus cap = _capabilities[i];
                bool ok = true;
                List<string> errors = new List<string>();
                for (int j = 0; j < cap.PatchTypes.Length; j++)
                {
                    Type pt = cap.PatchTypes[j];
                    try
                    {
                        _harmony.CreateClassProcessor(pt).Patch();
                    }
                    catch (Exception ex)
                    {
                        ok = false;
                        errors.Add(pt.Name + ": " + ex.Message);
                        Debug.LogWarning("[DreamPact] Patch skipped (" + pt.Name + "): " + ex.Message);
                    }
                }
                cap.IsHealthy = ok;
                cap.ErrorSummary = errors.Count == 0 ? string.Empty : string.Join("; ", errors.ToArray());
                if (!ok) degraded++;
            }
            return degraded;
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
