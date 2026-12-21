using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ShapeOfDreamsSaveManager
{
    /// <summary>
    /// DewNetworkManager.RestartAsync intentionally clears continueData before it
    /// tears down the current network session. For a guarded in-game restore we
    /// put the selected save back immediately after the async method reaches its
    /// first await, so the newly-created PlayGame session follows the exact same
    /// Continue path as the title screen.
    /// </summary>
    [HarmonyPatch]
    internal static class SafeSessionHotLoadBridge
    {
        private static DewPersistence.GameData _pendingData;
        private static DewPersistence.GameData _previousData;
        private static DewLobbyType _previousLobbyType;
        private static int _operationId;
        private static bool _armed;

        internal static bool IsArmed
        {
            get { return _armed; }
        }

        internal static bool Arm(DewPersistence.GameData data, int operationId)
        {
            if (data == null || operationId <= 0 || DewNetworkManager.startSettings == null)
            {
                return false;
            }

            _pendingData = data;
            _previousData = DewNetworkManager.startSettings.continueData;
            _previousLobbyType = DewNetworkManager.startSettings.lobbyType;
            _operationId = operationId;
            _armed = true;
            DewNetworkManager.startSettings.continueData = data;
            DewNetworkManager.startSettings.lobbyType = data.lobbyType;
            return true;
        }

        internal static void Abort(int operationId)
        {
            if (!_armed || operationId != _operationId)
            {
                return;
            }

            if (DewNetworkManager.startSettings != null &&
                ReferenceEquals(DewNetworkManager.startSettings.continueData, _pendingData))
            {
                DewNetworkManager.startSettings.continueData = _previousData;
                DewNetworkManager.startSettings.lobbyType = _previousLobbyType;
            }

            Clear();
        }

        internal static void Release(int operationId)
        {
            if (_armed && operationId == _operationId)
            {
                Clear();
            }
        }

        internal static void MarkPlayGameServerStarted()
        {
            if (!_armed)
            {
                return;
            }

            int operationId = _operationId;
            Clear();
            Debug.Log("[ShapeOfDreamsSaveManager] Safe session hot-load entered the fresh PlayGame server (operation " +
                operationId.ToString() + ").");
        }

        internal static string SuspendContinueWarningCheck()
        {
            if (!_armed || DewSave.profileContinue == null ||
                string.IsNullOrEmpty(DewSave.profileContinue.continueData))
            {
                return null;
            }

            // PlayLobbyManager treats any profile Continue data as proof that
            // Start Game is beginning a new run and shows a destructive warning.
            // During an armed restore, startSettings.continueData already owns the
            // selected save. Hide only this synchronous check so the normal lobby
            // validation and StartGame_Imp path can continue without a second,
            // misleading confirmation.
            string continueData = DewSave.profileContinue.continueData;
            DewSave.profileContinue.continueData = null;
            return continueData;
        }

        internal static void RestoreContinueWarningCheck(string continueData)
        {
            if (continueData != null && DewSave.profileContinue != null)
            {
                DewSave.profileContinue.continueData = continueData;
            }
        }

        private static void Clear()
        {
            _pendingData = null;
            _previousData = null;
            _previousLobbyType = default(DewLobbyType);
            _operationId = 0;
            _armed = false;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(DewNetworkManager), "RestartAsync", Type.EmptyTypes);
        }

        private static void Postfix()
        {
            if (!_armed || _pendingData == null || DewNetworkManager.startSettings == null)
            {
                return;
            }

            // RestartAsync clears this field before its first one-second await.
            // Harmony's postfix runs after the async wrapper returns at that await.
            DewNetworkManager.startSettings.continueData = _pendingData;
            Debug.Log("[ShapeOfDreamsSaveManager] Restored selected Continue data after session restart cleanup was armed.");
        }
    }

    /// <summary>
    /// The lobby's compiler-generated Start Game callback displays the standard
    /// "Continue progress will be lost" warning whenever profileContinue is set.
    /// That warning is correct for a genuinely new run, but not for our armed
    /// restore: the selected save is already carried by startSettings. Temporarily
    /// hide the profile value for this one synchronous check, then restore it.
    /// Normal Start Game and Restart behavior are untouched when no restore is armed.
    /// </summary>
    [HarmonyPatch]
    internal static class SafeSessionHotLoadContinueWarningPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(PlayLobbyManager), "<StartGame>b__29_0", Type.EmptyTypes);
        }

        private static void Prefix(out string __state)
        {
            __state = SafeSessionHotLoadBridge.SuspendContinueWarningCheck();
        }

        private static Exception Finalizer(Exception __exception, string __state)
        {
            SafeSessionHotLoadBridge.RestoreContinueWarningCheck(__state);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(PlayGameManager), "OnLateStartServer")]
    internal static class SafeSessionHotLoadServerStartPatch
    {
        private static void Prefix()
        {
            // The fresh PlayGame manager can now consume startSettings.continueData.
            // Only release our static reference; never clear the game's field here.
            SafeSessionHotLoadBridge.MarkPlayGameServerStarted();
        }
    }
}
