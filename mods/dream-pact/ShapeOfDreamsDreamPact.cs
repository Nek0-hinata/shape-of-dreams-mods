using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using ShapeOfDreamsDreamPact.AntiCheat;
using ShapeOfDreamsDreamPact.Core;
using ShapeOfDreamsDreamPact.Escort;
using ShapeOfDreamsDreamPact.Network;
using ShapeOfDreamsDreamPact.Patches;
using ShapeOfDreamsDreamPact.Protection;
using ShapeOfDreamsDreamPact.UI;

namespace ShapeOfDreamsDreamPact
{
    public sealed class ShapeOfDreamsDreamPact : ModBehaviour
    {
        private const string DataFolderName = "ShapeOfDreamsDreamPact";
        private const string HarmonyId = "com.yemengqi.shapeofdreams.dreampact.v1";

        internal static ShapeOfDreamsDreamPact Instance { get; private set; }

        internal ModConfig Config { get; private set; }
        internal PactSyncService Sync { get; private set; }
        internal AntiCheatService AntiCheat { get; private set; }
        internal AntiYoinkService AntiYoink { get; private set; }
        internal EquipmentLockService EquipmentLock { get; private set; }
        internal AtomicSlotSwapController SlotSwap { get; private set; }
        internal QuickDismantleService QuickDismantle { get; private set; }
        internal JonasGuardService JonasGuard { get; private set; }
        internal RiftReadinessService RiftReadiness { get; private set; }
        internal BossReadyCheckService BossReadyCheck { get; private set; }
        internal LobbyQolService LobbyQol { get; private set; }
        internal PatchHost Patches { get; private set; }
        internal PactMenuIntegration MenuIntegration { get; private set; }
        internal EquipmentLockOverlay LockOverlay { get; private set; }
        internal SquadHudOverlay SquadHud { get; private set; }
        internal ReadyCheckBanner ReadyBanner { get; private set; }
        internal PactSettingsWindow Window { get; private set; }

        internal string CurrentStatus { get; private set; }

        private string DataFolder
        {
            get { return Path.Combine(Application.persistentDataPath, DataFolderName); }
        }

        private void Awake()
        {
            Instance = this;
            Config = new ModConfig(DataFolder);
            RefreshGameplayAlteringFlag();

            Loc.Initialize(DataFolder, delegate { return Config == null ? "auto" : Config.Data.LanguageOverride; });
            CurrentStatus = Loc.T("梦境契约已就绪（按 F10 打开联机护航与公平审计面板）。", "DreamPact ready (press F10 for Co-op Guard & Fair-Play Hub).");

            Sync = new PactSyncService(GetConfig);
            AntiCheat = new AntiCheatService(GetConfig, SetStatus);
            AntiYoink = new AntiYoinkService(GetConfig);
            EquipmentLock = new EquipmentLockService(GetConfig, SetStatus, DataFolder);
            SlotSwap = new AtomicSlotSwapController(GetConfig, SetStatus);
            QuickDismantle = new QuickDismantleService(GetConfig, EquipmentLock, Sync, SetStatus);
            JonasGuard = new JonasGuardService(GetConfig);
            RiftReadiness = new RiftReadinessService(GetConfig, Sync);
            BossReadyCheck = new BossReadyCheckService(GetConfig, RiftReadiness, JonasGuard);
            LobbyQol = new LobbyQolService(GetConfig);

            Window = new PactSettingsWindow(this);
            MenuIntegration = new PactMenuIntegration(delegate { Window.Open(0); });
            LockOverlay = new EquipmentLockOverlay(EquipmentLock);
            SquadHud = new SquadHudOverlay(GetConfig, AntiCheat, delegate(string guid) { Window.OpenInspectorForPlayer(guid); });
            ReadyBanner = new ReadyCheckBanner(BossReadyCheck);

            Patches = new PatchHost(HarmonyId);
            int degraded = Patches.InstallAll();

            Window.Initialize();
            MenuIntegration.Initialize();
            SquadHud.Initialize();
            ReadyBanner.Initialize();
            DewSave.onSettingsChanged += OnGameSettingsChanged;

            RegisterConsoleCommand(typeof(ShapeOfDreamsDreamPact).GetMethod("CmdToggleWindow"), "sod_pact", "Toggle DreamPact Co-op Guard & Fair-Play Hub.");
            RegisterConsoleCommand(typeof(ShapeOfDreamsDreamPact).GetMethod("CmdStatus"), "sod_pact_status", "Show DreamPact mode, isAlteringGameplay state, and lobby integrity.");
            RegisterConsoleCommand(typeof(ShapeOfDreamsDreamPact).GetMethod("CmdAudit"), "sod_pact_audit", "Print Squad Fair-Play forensic audit table.");
            RegisterConsoleCommand(typeof(ShapeOfDreamsDreamPact).GetMethod("CmdSave"), "sod_pact_save", "Save DreamPact settings to disk.");

            Debug.Log(string.Format(
                "[DreamPact] v1.0.0 loaded (isAlteringGameplay={0}, degradedCaps={1}, lang={2}, keys={3}, game={4}).",
                Config.IsAlteringGameplay,
                degraded,
                Loc.CurrentLanguage(),
                Loc.EmbeddedKeyCount,
                Application.version));
        }

        private void OnDestroy()
        {
            DewSave.onSettingsChanged -= OnGameSettingsChanged;
            if (ReadyBanner != null) ReadyBanner.Dispose();
            if (SquadHud != null) SquadHud.Dispose();
            if (LockOverlay != null) LockOverlay.Dispose();
            if (MenuIntegration != null) MenuIntegration.Dispose();
            if (Window != null) Window.Dispose();
            if (LobbyQol != null) LobbyQol.Dispose();
            if (BossReadyCheck != null) BossReadyCheck.Dispose();
            if (RiftReadiness != null) RiftReadiness.Dispose();
            if (JonasGuard != null) JonasGuard.Dispose();
            if (QuickDismantle != null) QuickDismantle.Dispose();
            if (SlotSwap != null) SlotSwap.Dispose();
            if (EquipmentLock != null) EquipmentLock.Dispose();
            if (AntiYoink != null) AntiYoink.Dispose();
            if (AntiCheat != null) AntiCheat.Dispose();
            if (Sync != null) Sync.Dispose();
            if (Patches != null) Patches.Dispose();
            PactUiPrimitives.Dispose();
            if (Config != null) Config.Save();
            if (Instance == this) Instance = null;
            Debug.Log("[DreamPact] v1.0.0 unloaded cleanly.");
        }

        private void Update()
        {
            bool typing = ControlManager.IsInputFieldFocused();
            if (!typing && Config != null)
            {
                KeyCode toggleKey = Config.ToggleWindowKey;
                if (toggleKey != KeyCode.None && Input.GetKeyDown(toggleKey) && Window != null)
                {
                    Window.Toggle();
                }

                KeyCode hudKey = Config.ToggleSquadHudKey;
                if (hudKey != KeyCode.None && Input.GetKeyDown(hudKey))
                {
                    Config.Data.SquadHudEnabled = !Config.Data.SquadHudEnabled;
                    Config.Save();
                }
            }

            if (Sync != null) Sync.Update();
            if (AntiCheat != null) AntiCheat.Update();
            if (AntiYoink != null) AntiYoink.Update();
            if (EquipmentLock != null) EquipmentLock.Update();
            if (SlotSwap != null) SlotSwap.Update();
            if (QuickDismantle != null) QuickDismantle.Update();
            if (JonasGuard != null) JonasGuard.Update();
            if (BossReadyCheck != null) BossReadyCheck.Update();
            if (SquadHud != null) SquadHud.Update();
            if (ReadyBanner != null) ReadyBanner.Update();
            if (Window != null) Window.Update();
        }

        internal void SetStatus(string text)
        {
            CurrentStatus = text ?? string.Empty;
            Debug.Log("[DreamPact] " + CurrentStatus);
        }

        private static readonly System.Reflection.MethodInfo IsHostingCrossPlayMethod =
            HarmonyLib.AccessTools.Method(typeof(DewMod), "IsHostingCrossPlayLobby");
        private bool _lastAppliedAltering;
        private bool _hasAppliedAltering;

        internal static bool IsHostingCrossPlayLobbySafe()
        {
            if (IsHostingCrossPlayMethod == null) return false;
            try
            {
                object res = IsHostingCrossPlayMethod.Invoke(null, null);
                if (res is bool) return (bool)res;
            }
            catch
            {
            }
            return false;
        }

        internal bool AreHostMutationsAllowed()
        {
            if (Config == null || Config.Data.PureClientCrossPlayMode) return false;
            if (IsHostingCrossPlayLobbySafe()) return false;
            return true;
        }

        internal void RefreshGameplayAlteringFlag()
        {
            bool alters = Config != null && Config.IsAlteringGameplay;
            bool changed = _hasAppliedAltering && (_lastAppliedAltering != alters);
            _hasAppliedAltering = true;
            _lastAppliedAltering = alters;

            if (instance != null)
            {
                instance.isAlteringGameplay = alters;
            }

            if (!changed) return;

            bool isLeader = false;
            try
            {
                LobbyManager lm = ManagerBase<LobbyManager>.softInstance;
                isLeader = lm != null && lm.isLobbyLeader;
            }
            catch
            {
            }

            if (alters && IsHostingCrossPlayLobbySafe())
            {
                SetStatus(Loc.T(
                    "当前处于跨平台房间：房主玩法修改已暂缓生效，请重建普通房间以启用 [MOD] 护航。",
                    "Active Cross-Play lobby detected: host mutations deferred until you create a new non-Cross-Play lobby."));
            }
            else if (isLeader)
            {
                SetStatus(Loc.T(
                    "已更新玩法标记（[MOD] / 跨平台状态将在重新创建房间后完全同步）。",
                    "Updated gameplay flag ([MOD] / Cross-Play lobby badge syncs cleanly on next created lobby)."));
            }
        }

        internal void RefreshAllLocalization()
        {
            if (MenuIntegration != null) MenuIntegration.RefreshLocalization();
            if (SquadHud != null) SquadHud.RefreshLocalization();
            if (ReadyBanner != null) ReadyBanner.RefreshLocalization();
            if (Window != null) Window.RefreshLocalization();
        }

        private ModConfig GetConfig()
        {
            return Config;
        }

        private void OnGameSettingsChanged()
        {
            RefreshAllLocalization();
        }

        // Public instance methods required by ModBehaviour.RegisterConsoleCommand
        public void CmdToggleWindow()
        {
            if (Window != null) Window.Toggle();
        }

        public void CmdStatus()
        {
            bool alters = Config != null && Config.IsAlteringGameplay;
            string mode = alters ? "Host Co-op Guardian" : "Pure Client (Cross-Play Safe)";
            bool stealth = AntiCheat != null && AntiCheat.Policy.IsStealthModdedLobby;
            Debug.Log(string.Format("[DreamPact] Mode={0}, isAlteringGameplay={1}, StealthModdedLobby={2}, LockedItems={3}",
                mode, alters, stealth, EquipmentLock != null ? EquipmentLock.Store.LockedCount : 0));
        }

        public void CmdAudit()
        {
            if (AntiCheat == null) return;
            IList<PlayerAuditState> list = AntiCheat.Policy.GetAllPlayersSnapshot();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[DreamPact] Squad Fair-Play Audit:");
            for (int i = 0; i < list.Count; i++)
            {
                sb.AppendLine(AntiCheat.Policy.BuildForensicReport(list[i].PlayerGuid, Loc.IsChinese()));
            }
            Debug.Log(sb.ToString());
        }

        public void CmdSave()
        {
            if (Config != null) Config.Save();
            SetStatus(Loc.T("梦境契约配置已保存。", "DreamPact configuration saved."));
        }
    }
}
