using System;
using System.Collections.Generic;
using Mirror;
using ShapeOfDreamsDreamPact.Core;

namespace ShapeOfDreamsDreamPact.AntiCheat
{
    /// <summary>
    /// Inspects DewMod.loadedInstances, LobbyInstance.isModded, GameSettingsManager.customData,
    /// and ConsoleManager.isCheatEnabled to construct a zero-FP HostModCompatibilityProfile.
    /// </summary>
    internal static class HostModCompatDetector
    {
        public static HostModCompatibilityProfile Detect(AntiCheatPolicyEngine policyEngine)
        {
            bool isLobbyModded = false;
            try
            {
                LobbyManager lm = ManagerBase<LobbyManager>.softInstance;
                if (lm != null && lm.service != null && lm.service.currentLobby != null)
                {
                    isLobbyModded = lm.service.currentLobby.isModded;
                }
                else if (NetworkServer.active)
                {
                    isLobbyModded = DewMod.isGameplayAltered;
                }
            }
            catch
            {
            }

            List<string> activeGameplayModIds = new List<string>();
            if (NetworkServer.active || !NetworkClient.active)
            {
                try
                {
                    List<LoadedModInstance> loaded = DewMod.loadedInstances;
                    if (loaded != null)
                    {
                        for (int i = 0; i < loaded.Count; i++)
                        {
                            LoadedModInstance inst = loaded[i];
                            if (inst == null || !inst.isAlteringGameplay) continue;
                            string id = (inst.mod != null && inst.mod.metadata != null) ? inst.mod.metadata.id : null;
                            if (!string.IsNullOrEmpty(id))
                            {
                                activeGameplayModIds.Add(id);
                            }
                        }
                    }
                }
                catch
                {
                }
            }

            List<string> customDataKeys = new List<string>();
            try
            {
                GameSettingsManager gsm = NetworkedManagerBase<GameSettingsManager>.softInstance;
                if (gsm != null && gsm.customData != null)
                {
                    foreach (KeyValuePair<string, string> kv in gsm.customData)
                    {
                        if (!string.IsNullOrEmpty(kv.Key))
                        {
                            customDataKeys.Add(kv.Key);
                        }
                    }
                }
            }
            catch
            {
            }

            bool isCheatEnabled = false;
            try
            {
                ConsoleManager cm = NetworkedManagerBase<ConsoleManager>.softInstance;
                if (cm != null)
                {
                    isCheatEnabled = cm.isCheatEnabled;
                }
            }
            catch
            {
            }

            return policyEngine.BuildHostCompatibility(isLobbyModded, activeGameplayModIds, customDataKeys, isCheatEnabled);
        }
    }
}
