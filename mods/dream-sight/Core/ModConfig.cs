using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace ShapeOfDreamsDreamSight.Core
{
    public enum DreamSightPreset
    {
        Balanced = 0,
        CoopChaos = 1,
        PotatoFps = 2,
        Custom = 3
    }

    public enum FriendlyTintScope
    {
        Off = 0,
        GroundTelegraphsOnly = 1,
        AllAllySkillVfx = 2
    }

    public enum ColorblindPalette
    {
        ClassicCrimson = 0,
        HighVisAmber = 1,
        ProtanDeutanSafe = 2,
        TritanopiaSafe = 3
    }

    public enum CursorStyle
    {
        HaloAndDot = 0,
        TacticalCrosshair = 1,
        CompactRing = 2,
        MinimalDot = 3
    }

    public enum ExpOrbTintStyle
    {
        Off = 0,
        PaleTeal = 1,
        SoftGold = 2
    }

    public sealed class DreamSightConfig
    {
        public int SchemaVersion = 1;
        public string LanguageOverride = "auto";
        public DreamSightPreset ActivePreset = DreamSightPreset.Balanced;

        // Hotkeys (stored as string KeyCode names so Core/ stays zero-Unity-dependency)
        public string ToggleWindowKey = "F3";
        public string QuickToggleKey = "F3";
        public bool QuickToggleRequiresShift = true;

        // Master switches & compatibility
        public bool EnableVfxClarity = true;
        public bool CompatCrisisPerfOnly = false;
        public bool OverrideVanillaOtherPlayerDimming = true;

        // Pillar 1: 5-Channel VFX Clarity
        public float SelfVfxOpacity = 0.80f;
        public float SelfHdrSuppression = 0.80f;
        public float AllyVfxOpacity = 0.45f;
        public float AllyHdrSuppression = 0.35f;
        public float EnemyNonTelegraphOpacity = 1.00f;
        public bool AllowEnemyNonTelegraphDim = false;

        // Friend-vs-Foe AoE & Enemy Telegraph clarity
        public FriendlyTintScope FriendlyAoETintScope = FriendlyTintScope.GroundTelegraphsOnly;
        public float FriendlyAoEHueDegrees = 190f;
        public bool EnhanceEnemyTelegraphs = true;
        public float EnemyTelegraphBorderBoost = 0.15f;
        public ColorblindPalette DangerPalette = ColorblindPalette.ClassicCrimson;

        // Purple XP Orb de-escalation
        public bool DeescalateExpOrbs = true;
        public float ExpOrbVisualScale = 0.70f;
        public float ExpOrbOpacity = 0.55f;
        public ExpOrbTintStyle ExpOrbTint = ExpOrbTintStyle.PaleTeal;

        // Comfort filters (Camera Shake & Screen Flash / Volume)
        public float SelfCameraShakeScale = 0.75f;
        public float AllyCameraShakeScale = 0.20f;
        public float EnemyCameraShakeScale = 0.85f;
        public float SelfScreenFlashScale = 0.65f;
        public float AllyScreenFlashScale = 0.15f;
        public float EnemyScreenFlashScale = 0.85f;

        // High-Contrast Procedural Combat Cursor
        public bool EnableCombatCursor = true;
        public CursorStyle CombatCursorStyle = CursorStyle.HaloAndDot;
        public float CombatCursorSize = 36f;
        public float CombatCursorOpacity = 0.92f;
        public bool CombatCursorStatusRing = true;
        public bool ShowCombatCursorInMenus = false;

        // Pillar 2: Real-Time Crisis HUD, OSP & Pillars
        public bool EnableCrisisHud = true;
        public bool ShowOspIndicator = true;
        public bool ShowLifelineBadge = true;
        public bool ShowFatalDebuffBanners = true;
        public bool ShowCursePills = true;
        public bool ShowHardCcAlert = true;
        public bool ShowHighDotAlert = true;
        public bool ShowMirageEliteAlert = true;
        public bool ShowOffscreenPillarPointers = true;
        public bool ShowOffscreenMiragePointers = true;
        public float LowHpAlertThreshold = 0.30f;
        public int HighDotStackThreshold = 5;
        public float MirageWarningRadius = 22f;
        public int MaxCrisisPills = 5;
        public int MaxOffscreenPointers = 6;
        public float HudScale = 1.0f;
        public float CrisisHudOffsetX = 0f;
        public float CrisisHudOffsetY = 0f;
        public float OspOffsetX = 0f;
        public float OspOffsetY = 0f;

        // Audio Coach
        public bool EnableAudioCoach = true;
        public float AudioCoachVolume = 0.85f;
        public bool AudioCueOspTriggered = true;
        public bool AudioCueOspBlocked = true;
        public bool AudioCueFatalCurse = true;
        public bool AudioCueHardCc = true;
        public bool AudioCueLowHp = true;
        public bool AudioCuePillarSpawn = true;

        // Pillar 3: Legit Pure-Client FPS Optimizer
        public bool EnableAdaptivePerfBudgeter = true;
        public int TargetFps = 60;
        public int MaxNonEnemyPointLights = 12;
        public bool TrimFxGibsUnderPressure = true;
        public bool TrimFxMeshTrailsUnderPressure = true;
        public bool TrimExtraElementalEmitters = true;
        public bool ForceDisableGibs = false;
        public bool ForceDisableMeshTrails = false;
        public bool ForceDisableExtraElemental = false;
        public bool BridgeGraphicsManagerPressure = false;

        // Damage Number Coalescer & Throttler
        public bool EnableDamageNumberOptimizer = true;
        public float DamageNumberCoalesceMs = 180f;
        public int MaxActiveDamageNumbers = 48;
        public bool CoalesceCritsInHighPressure = false;
        public float DamageNumberScale = 1.0f;

        // Client-Only Visual Cleanup Accelerator
        public bool EnableClientVfxCleanup = true;
        public float StuckVfxTimeoutSeconds = 20f;
        public int PoolSoftCap = 220;
        public bool TrimDeadMonsterVisualEmitters = false;

        // Potato Scene Optimizers (Opt-in, reversible, reflection-only)
        public bool DisableNonImportantVolumetricFog = false;
        public bool TrimTerrainFoliage = false;

        // Telemetry pill
        public bool ShowMiniPerfPill = false;

        public static DreamSightConfig CreateDefault()
        {
            DreamSightConfig cfg = new DreamSightConfig();
            ApplyPreset(cfg, DreamSightPreset.Balanced);
            return cfg;
        }

        public static void ApplyPreset(DreamSightConfig cfg, DreamSightPreset preset)
        {
            if (cfg == null || preset == DreamSightPreset.Custom) return;
            cfg.ActivePreset = preset;

            if (preset == DreamSightPreset.Balanced)
            {
                cfg.SelfVfxOpacity = 0.80f;
                cfg.SelfHdrSuppression = 0.80f;
                cfg.AllyVfxOpacity = 0.45f;
                cfg.AllyHdrSuppression = 0.35f;
                cfg.EnemyNonTelegraphOpacity = 1.00f;
                cfg.AllowEnemyNonTelegraphDim = false;
                cfg.OverrideVanillaOtherPlayerDimming = true;

                cfg.FriendlyAoETintScope = FriendlyTintScope.GroundTelegraphsOnly;
                cfg.FriendlyAoEHueDegrees = 190f;
                cfg.EnhanceEnemyTelegraphs = true;
                cfg.EnemyTelegraphBorderBoost = 0.15f;
                cfg.DangerPalette = ColorblindPalette.ClassicCrimson;

                cfg.DeescalateExpOrbs = true;
                cfg.ExpOrbVisualScale = 0.70f;
                cfg.ExpOrbOpacity = 0.55f;
                cfg.ExpOrbTint = ExpOrbTintStyle.PaleTeal;

                cfg.SelfCameraShakeScale = 0.75f;
                cfg.AllyCameraShakeScale = 0.20f;
                cfg.EnemyCameraShakeScale = 0.85f;
                cfg.SelfScreenFlashScale = 0.65f;
                cfg.AllyScreenFlashScale = 0.15f;
                cfg.EnemyScreenFlashScale = 0.85f;

                cfg.EnableAdaptivePerfBudgeter = true;
                cfg.TargetFps = 60;
                cfg.MaxNonEnemyPointLights = 12;
                cfg.TrimFxGibsUnderPressure = true;
                cfg.TrimFxMeshTrailsUnderPressure = true;
                cfg.TrimExtraElementalEmitters = true;
                cfg.ForceDisableGibs = false;
                cfg.ForceDisableMeshTrails = false;
                cfg.ForceDisableExtraElemental = false;
                cfg.BridgeGraphicsManagerPressure = false;

                cfg.EnableDamageNumberOptimizer = true;
                cfg.DamageNumberCoalesceMs = 180f;
                cfg.MaxActiveDamageNumbers = 48;
                cfg.CoalesceCritsInHighPressure = false;
                cfg.DamageNumberScale = 1.0f;

                cfg.EnableClientVfxCleanup = true;
                cfg.StuckVfxTimeoutSeconds = 20f;
                cfg.PoolSoftCap = 220;
                cfg.TrimDeadMonsterVisualEmitters = false;

                cfg.DisableNonImportantVolumetricFog = false;
                cfg.TrimTerrainFoliage = false;
                cfg.ShowMiniPerfPill = false;
            }
            else if (preset == DreamSightPreset.CoopChaos)
            {
                cfg.SelfVfxOpacity = 0.55f;
                cfg.SelfHdrSuppression = 0.55f;
                cfg.AllyVfxOpacity = 0.18f;
                cfg.AllyHdrSuppression = 0.15f;
                cfg.EnemyNonTelegraphOpacity = 1.00f;
                cfg.AllowEnemyNonTelegraphDim = false;
                cfg.OverrideVanillaOtherPlayerDimming = true;

                cfg.FriendlyAoETintScope = FriendlyTintScope.AllAllySkillVfx;
                cfg.FriendlyAoEHueDegrees = 190f;
                cfg.EnhanceEnemyTelegraphs = true;
                cfg.EnemyTelegraphBorderBoost = 0.25f;
                cfg.DangerPalette = ColorblindPalette.ClassicCrimson;

                cfg.DeescalateExpOrbs = true;
                cfg.ExpOrbVisualScale = 0.65f;
                cfg.ExpOrbOpacity = 0.45f;
                cfg.ExpOrbTint = ExpOrbTintStyle.PaleTeal;

                cfg.SelfCameraShakeScale = 0.40f;
                cfg.AllyCameraShakeScale = 0.00f;
                cfg.EnemyCameraShakeScale = 0.70f;
                cfg.SelfScreenFlashScale = 0.35f;
                cfg.AllyScreenFlashScale = 0.00f;
                cfg.EnemyScreenFlashScale = 0.75f;

                cfg.EnableAdaptivePerfBudgeter = true;
                cfg.TargetFps = 60;
                cfg.MaxNonEnemyPointLights = 6;
                cfg.TrimFxGibsUnderPressure = true;
                cfg.TrimFxMeshTrailsUnderPressure = true;
                cfg.TrimExtraElementalEmitters = true;
                cfg.ForceDisableGibs = false;
                cfg.ForceDisableMeshTrails = false;
                cfg.ForceDisableExtraElemental = false;
                cfg.BridgeGraphicsManagerPressure = false;

                cfg.EnableDamageNumberOptimizer = true;
                cfg.DamageNumberCoalesceMs = 250f;
                cfg.MaxActiveDamageNumbers = 32;
                cfg.CoalesceCritsInHighPressure = false;
                cfg.DamageNumberScale = 0.92f;

                cfg.EnableClientVfxCleanup = true;
                cfg.StuckVfxTimeoutSeconds = 15f;
                cfg.PoolSoftCap = 180;
                cfg.TrimDeadMonsterVisualEmitters = false;

                cfg.DisableNonImportantVolumetricFog = false;
                cfg.TrimTerrainFoliage = false;
                cfg.ShowMiniPerfPill = false;
            }
            else if (preset == DreamSightPreset.PotatoFps)
            {
                cfg.SelfVfxOpacity = 0.35f;
                cfg.SelfHdrSuppression = 0.35f;
                cfg.AllyVfxOpacity = 0.08f;
                cfg.AllyHdrSuppression = 0.08f;
                cfg.EnemyNonTelegraphOpacity = 1.00f;
                cfg.AllowEnemyNonTelegraphDim = false;
                cfg.OverrideVanillaOtherPlayerDimming = true;

                cfg.FriendlyAoETintScope = FriendlyTintScope.AllAllySkillVfx;
                cfg.FriendlyAoEHueDegrees = 190f;
                cfg.EnhanceEnemyTelegraphs = true;
                cfg.EnemyTelegraphBorderBoost = 0.25f;
                cfg.DangerPalette = ColorblindPalette.HighVisAmber;

                cfg.DeescalateExpOrbs = true;
                cfg.ExpOrbVisualScale = 0.50f;
                cfg.ExpOrbOpacity = 0.35f;
                cfg.ExpOrbTint = ExpOrbTintStyle.PaleTeal;

                cfg.SelfCameraShakeScale = 0.25f;
                cfg.AllyCameraShakeScale = 0.00f;
                cfg.EnemyCameraShakeScale = 0.40f;
                cfg.SelfScreenFlashScale = 0.20f;
                cfg.AllyScreenFlashScale = 0.00f;
                cfg.EnemyScreenFlashScale = 0.50f;

                cfg.EnableAdaptivePerfBudgeter = true;
                cfg.TargetFps = 90;
                cfg.MaxNonEnemyPointLights = 0;
                cfg.TrimFxGibsUnderPressure = true;
                cfg.TrimFxMeshTrailsUnderPressure = true;
                cfg.TrimExtraElementalEmitters = true;
                cfg.ForceDisableGibs = true;
                cfg.ForceDisableMeshTrails = true;
                cfg.ForceDisableExtraElemental = true;
                cfg.BridgeGraphicsManagerPressure = true;

                cfg.EnableDamageNumberOptimizer = true;
                cfg.DamageNumberCoalesceMs = 350f;
                cfg.MaxActiveDamageNumbers = 18;
                cfg.CoalesceCritsInHighPressure = true;
                cfg.DamageNumberScale = 0.85f;

                cfg.EnableClientVfxCleanup = true;
                cfg.StuckVfxTimeoutSeconds = 10f;
                cfg.PoolSoftCap = 120;
                cfg.TrimDeadMonsterVisualEmitters = true;

                cfg.DisableNonImportantVolumetricFog = true;
                cfg.TrimTerrainFoliage = true;
                cfg.ShowMiniPerfPill = true;
            }

            cfg.Sanitize();
        }

        public static DreamSightPreset NextPreset(DreamSightPreset current)
        {
            if (current == DreamSightPreset.Balanced) return DreamSightPreset.CoopChaos;
            if (current == DreamSightPreset.CoopChaos) return DreamSightPreset.PotatoFps;
            return DreamSightPreset.Balanced;
        }

        public void Sanitize()
        {
            SchemaVersion = 1;
            if (string.IsNullOrWhiteSpace(LanguageOverride)) LanguageOverride = "auto";
            if (string.IsNullOrWhiteSpace(ToggleWindowKey)) ToggleWindowKey = "F3";
            if (string.IsNullOrWhiteSpace(QuickToggleKey)) QuickToggleKey = "F3";

            SelfVfxOpacity = Clamp(SelfVfxOpacity, 0f, 1f);
            SelfHdrSuppression = Clamp(SelfHdrSuppression, 0f, 1f);
            AllyVfxOpacity = Clamp(AllyVfxOpacity, 0f, 1f);
            AllyHdrSuppression = Clamp(AllyHdrSuppression, 0f, 1f);
            EnemyNonTelegraphOpacity = AllowEnemyNonTelegraphDim ? Clamp(EnemyNonTelegraphOpacity, 0.35f, 1f) : 1f;

            FriendlyAoEHueDegrees = WrapDegrees(FriendlyAoEHueDegrees);
            EnemyTelegraphBorderBoost = Clamp(EnemyTelegraphBorderBoost, 0f, 0.50f);

            ExpOrbVisualScale = Clamp(ExpOrbVisualScale, 0.35f, 1.0f);
            ExpOrbOpacity = Clamp(ExpOrbOpacity, 0.15f, 1.0f);

            SelfCameraShakeScale = Clamp(SelfCameraShakeScale, 0f, 1f);
            AllyCameraShakeScale = Clamp(AllyCameraShakeScale, 0f, 1f);
            EnemyCameraShakeScale = Clamp(EnemyCameraShakeScale, 0f, 1f);
            SelfScreenFlashScale = Clamp(SelfScreenFlashScale, 0f, 1f);
            AllyScreenFlashScale = Clamp(AllyScreenFlashScale, 0f, 1f);
            EnemyScreenFlashScale = Clamp(EnemyScreenFlashScale, 0f, 1f);

            CombatCursorSize = Clamp(CombatCursorSize, 20f, 72f);
            CombatCursorOpacity = Clamp(CombatCursorOpacity, 0.25f, 1f);

            LowHpAlertThreshold = Clamp(LowHpAlertThreshold, 0.10f, 0.60f);
            HighDotStackThreshold = ClampInt(HighDotStackThreshold, 2, 20);
            MirageWarningRadius = Clamp(MirageWarningRadius, 8f, 45f);
            MaxCrisisPills = ClampInt(MaxCrisisPills, 2, 8);
            MaxOffscreenPointers = ClampInt(MaxOffscreenPointers, 1, 10);
            HudScale = Clamp(HudScale, 0.70f, 1.50f);
            CrisisHudOffsetX = Clamp(CrisisHudOffsetX, -800f, 800f);
            CrisisHudOffsetY = Clamp(CrisisHudOffsetY, -450f, 450f);
            OspOffsetX = Clamp(OspOffsetX, -800f, 800f);
            OspOffsetY = Clamp(OspOffsetY, -450f, 450f);

            AudioCoachVolume = Clamp(AudioCoachVolume, 0f, 1f);

            TargetFps = ClampInt(TargetFps, 30, 240);
            MaxNonEnemyPointLights = ClampInt(MaxNonEnemyPointLights, 0, 32);

            DamageNumberCoalesceMs = Clamp(DamageNumberCoalesceMs, 0f, 600f);
            MaxActiveDamageNumbers = ClampInt(MaxActiveDamageNumbers, 8, 120);
            DamageNumberScale = Clamp(DamageNumberScale, 0.60f, 1.30f);

            StuckVfxTimeoutSeconds = Clamp(StuckVfxTimeoutSeconds, 8f, 90f);
            PoolSoftCap = ClampInt(PoolSoftCap, 60, 600);
        }

        public DreamSightConfig Clone()
        {
            string json = JsonConvert.SerializeObject(this);
            DreamSightConfig copy = JsonConvert.DeserializeObject<DreamSightConfig>(json);
            if (copy == null) copy = CreateDefault();
            copy.Sanitize();
            return copy;
        }

        public static DreamSightConfig LoadFromFile(string path, out string error)
        {
            error = string.Empty;
            if (string.IsNullOrEmpty(path)) return CreateDefault();

            string backupPath = path + ".bak";
            DreamSightConfig loaded;
            if (TryDeserializeFile(path, out loaded, out error))
            {
                loaded.Sanitize();
                return loaded;
            }

            string backupError;
            if (TryDeserializeFile(backupPath, out loaded, out backupError))
            {
                loaded.Sanitize();
                if (!string.IsNullOrEmpty(error))
                {
                    error = "Primary config corrupted (" + error + "); restored backup.";
                }
                return loaded;
            }

            return CreateDefault();
        }

        public static bool SaveToFile(string path, DreamSightConfig cfg, out string error)
        {
            error = string.Empty;
            if (string.IsNullOrEmpty(path) || cfg == null)
            {
                error = "Invalid config path or null config.";
                return false;
            }

            try
            {
                cfg.Sanitize();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                string json = JsonConvert.SerializeObject(cfg, Formatting.Indented);
                string tmpPath = path + ".tmp";
                string bakPath = path + ".bak";

                File.WriteAllText(tmpPath, json, new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    try { File.Copy(path, bakPath, true); }
                    catch { }
                }
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                File.Move(tmpPath, path);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool TryDeserializeFile(string path, out DreamSightConfig cfg, out string error)
        {
            cfg = null;
            error = string.Empty;
            if (!File.Exists(path)) return false;
            try
            {
                string raw = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(raw))
                {
                    error = "Empty config file.";
                    return false;
                }
                cfg = JsonConvert.DeserializeObject<DreamSightConfig>(raw);
                if (cfg == null)
                {
                    error = "Deserialized null config.";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static float Clamp(float v, float min, float max)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return min;
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static float WrapDegrees(float deg)
        {
            if (float.IsNaN(deg) || float.IsInfinity(deg)) return 190f;
            float r = deg % 360f;
            return r < 0f ? r + 360f : r;
        }
    }
}
