using System;

namespace ShapeOfDreamsDreamPact.Core
{
    public sealed class PactConfigData
    {
        public int SchemaVersion = 1;
        public string LanguageOverride = "auto";

        // Dynamic isAlteringGameplay master toggle:
        // Fresh-install default = true (Cross-Play Pure Client Mode, isAlteringGameplay = false, zero [MOD] tag).
        // Explicitly opting into ANY host-mutating toggle or the 1-click Host Co-op Guardian preset sets this to false (isAlteringGameplay = true).
        public bool PureClientCrossPlayMode = true;

        // Hotkeys (stored as string key names so Core stays 100% Unity-free)
        public string ToggleWindowKeyName = "F10";
        public string ToggleSquadHudKeyName = "None";
        public string QuickDismantleKeyName = "Delete";
        public bool LockUsesAltRightClick = true;

        // Anti-Cheat & Fair-Play (Read-only MonitorAndAlert default -> Pure Client safe)
        public bool AntiCheatEnabled = true;
        public AntiCheatPolicy HostAntiCheatPolicy = AntiCheatPolicy.MonitorAndAlert;
        public int AutoKickTier1Strikes = 2;
        public bool AutoKickBroadcastNotice = true;
        public bool DetectStealthModdedLobbies = true;

        // Anti-Yoink (Host Opt-In -> enables [MOD] tag when turned ON)
        public bool AntiYoinkEnabled = false;
        public AntiYoinkMode AntiYoinkMode = AntiYoinkMode.TimedLock;
        public int AntiYoinkLockSeconds = 15;
        public int AntiYoinkRelockAfterPingSeconds = 0;
        public int AntiYoinkPostShareDismantleGraceSeconds = 3;
        public bool AntiYoinkAnnouncePingShare = false;

        // Equipment Protection (Lock & Shift-Swap are Pure Client ON by default; Host Quick Dismantle is Opt-In)
        public bool EquipmentLockEnabled = true;
        public bool LockBlocksDestructiveShrines = true;
        public bool ShiftDragSwapEnabled = true;
        public bool InInventoryDismantleHostEnabled = false;
        public float QuickDismantleHoldSeconds = 0.35f;

        // Squad Escort & Anti-Grief (Advisory default is non-blocking; mutating guards are Opt-In)
        public JonasGuardMode JonasGuardMode = JonasGuardMode.Off;
        public float JonasGraceShieldSeconds = 3.0f;
        public RiftReadinessMode RiftReadinessMode = RiftReadinessMode.Advisory;
        public float RiftSoftGateOverrideSeconds = 8.0f;
        public bool BossReadyCheckEnabled = false;
        public int BossReadyCheckTimeoutSeconds = 15;
        public bool BossReadyCheckProceedOnTimeout = false;

        // Lobby QoL (4P default = non-mutating; 2P/3P cap is Opt-In)
        public int CustomMaxPlayers = 4;
        public bool FixLobbyElapsedTime = true;

        // Squad HUD
        public bool SquadHudEnabled = true;
        public bool SquadHudShowSelf = false;
        public bool SquadHudLocked = false;
        public bool SquadHudFadeOutOfCombat = false;
        public float SquadHudScale = 1.0f;
        public float SquadHudPosX = 18f;
        public float SquadHudPosY = -120f;

        public void Sanitize()
        {
            if (SchemaVersion < 1) SchemaVersion = 1;
            if (string.IsNullOrEmpty(LanguageOverride)) LanguageOverride = "auto";
            if (string.IsNullOrEmpty(ToggleWindowKeyName)) ToggleWindowKeyName = "F10";
            if (string.IsNullOrEmpty(ToggleSquadHudKeyName)) ToggleSquadHudKeyName = "None";
            if (string.IsNullOrEmpty(QuickDismantleKeyName)) QuickDismantleKeyName = "Delete";

            AutoKickTier1Strikes = ClampInt(AutoKickTier1Strikes, 1, 5);
            AntiYoinkLockSeconds = ClampInt(AntiYoinkLockSeconds, 5, 60);
            AntiYoinkRelockAfterPingSeconds = ClampInt(AntiYoinkRelockAfterPingSeconds, 0, 60);
            AntiYoinkPostShareDismantleGraceSeconds = ClampInt(AntiYoinkPostShareDismantleGraceSeconds, 0, 15);
            QuickDismantleHoldSeconds = ClampFloat(QuickDismantleHoldSeconds, 0.15f, 1.5f);
            JonasGraceShieldSeconds = ClampFloat(JonasGraceShieldSeconds, 1.0f, 10.0f);
            RiftSoftGateOverrideSeconds = ClampFloat(RiftSoftGateOverrideSeconds, 3.0f, 20.0f);
            BossReadyCheckTimeoutSeconds = ClampInt(BossReadyCheckTimeoutSeconds, 10, 30);
            CustomMaxPlayers = ClampInt(CustomMaxPlayers, 2, 4);
            SquadHudScale = ClampFloat(SquadHudScale, 0.75f, 1.5f);
        }

        public static bool ComputeIsAlteringGameplay(PactConfigData cfg)
        {
            if (cfg == null || cfg.PureClientCrossPlayMode)
            {
                return false;
            }
            return cfg.AntiYoinkEnabled
                || cfg.HostAntiCheatPolicy == AntiCheatPolicy.SanitizeAndClamp
                || cfg.HostAntiCheatPolicy == AntiCheatPolicy.AutoKick
                || cfg.JonasGuardMode != JonasGuardMode.Off
                || cfg.RiftReadinessMode == RiftReadinessMode.SoftGate
                || cfg.BossReadyCheckEnabled
                || cfg.InInventoryDismantleHostEnabled
                || cfg.CustomMaxPlayers != 4;
        }

        public void ApplyPureClientCrossPlayPreset()
        {
            PureClientCrossPlayMode = true;
            AntiYoinkEnabled = false;
            HostAntiCheatPolicy = AntiCheatPolicy.MonitorAndAlert;
            JonasGuardMode = JonasGuardMode.Off;
            if (RiftReadinessMode == RiftReadinessMode.SoftGate)
            {
                RiftReadinessMode = RiftReadinessMode.Advisory;
            }
            BossReadyCheckEnabled = false;
            InInventoryDismantleHostEnabled = false;
            CustomMaxPlayers = 4;
            EquipmentLockEnabled = true;
            ShiftDragSwapEnabled = true;
            AntiCheatEnabled = true;
            SquadHudEnabled = true;
            Sanitize();
        }

        public void ApplyHostCoopGuardianPreset()
        {
            PureClientCrossPlayMode = false;
            AntiYoinkEnabled = true;
            AntiYoinkMode = AntiYoinkMode.TimedLock;
            AntiYoinkLockSeconds = 15;
            AntiYoinkPostShareDismantleGraceSeconds = 3;
            AntiCheatEnabled = true;
            HostAntiCheatPolicy = AntiCheatPolicy.MonitorAndAlert;
            JonasGuardMode = JonasGuardMode.WarnAndGrace;
            JonasGraceShieldSeconds = 3.0f;
            RiftReadinessMode = RiftReadinessMode.Advisory;
            BossReadyCheckEnabled = true;
            InInventoryDismantleHostEnabled = true;
            EquipmentLockEnabled = true;
            ShiftDragSwapEnabled = true;
            SquadHudEnabled = true;
            Sanitize();
        }

        private static int ClampInt(int val, int min, int max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }

        private static float ClampFloat(float val, float min, float max)
        {
            if (float.IsNaN(val) || float.IsInfinity(val)) return min;
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }
    }
}
