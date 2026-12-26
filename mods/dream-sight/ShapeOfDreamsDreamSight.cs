using System;
using System.Globalization;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using ShapeOfDreamsDreamSight.Core;
using ShapeOfDreamsDreamSight.Crisis;
using ShapeOfDreamsDreamSight.Patches;
using ShapeOfDreamsDreamSight.Performance;
using ShapeOfDreamsDreamSight.UI;
using ShapeOfDreamsDreamSight.Vfx;

namespace ShapeOfDreamsDreamSight
{
    /// <summary>
    /// DreamSight (梦境明眸) — Pure Client-Side Combat Clarity, Self/Ally/Enemy VFX Distinction,
    /// Real-Time Crisis HUD & Procedural Audio Coach, and Legit FPS Optimizer for Shape of Dreams.
    /// Strictly sets instance.isAlteringGameplay = false (v1.4.1 Cross-Play safe, zero [MOD] tag).
    /// </summary>
    public sealed class ShapeOfDreamsDreamSight : ModBehaviour
    {
        private const string ConfigFolderName = "ShapeOfDreamsDreamSight";
        private const string ConfigFileName = "config.json";

        internal static ShapeOfDreamsDreamSight Instance { get; private set; }

        internal DreamSightConfig Config { get; private set; }
        internal VfxVariantManager VfxVariants { get; private set; }
        internal AudioCoachService AudioCoach { get; private set; }
        internal CrisisMonitorService CrisisMonitor { get; private set; }
        internal RuntimePerfController Perf { get; private set; }
        internal DamageNumberRuntimeService DamageNumbers { get; private set; }
        internal ClientCleanupService Cleanup { get; private set; }
        internal PatchHost Patches { get; private set; }
        internal DreamSightUi Ui { get; private set; }
        internal string Status { get; private set; }

        private ZoneManager _subscribedZoneManager;
        private Action<EventInfoLoadRoom> _roomLoadedHandler;
        private KeyCode _toggleWindowKey = KeyCode.F3;
        private KeyCode _quickToggleKey = KeyCode.F3;

        private string DataFolder
        {
            get { return Path.Combine(Application.persistentDataPath, ConfigFolderName); }
        }

        private string ConfigPath
        {
            get { return Path.Combine(DataFolder, ConfigFileName); }
        }

        internal static string VersionText
        {
            get
            {
                Version v = typeof(ShapeOfDreamsDreamSight).Assembly.GetName().Version;
                return "v" + v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        private void Awake()
        {
            Instance = this;

            // HARD INVARIANT: DreamSight is 100% Pure Client-Side (Cross-Play safe, zero [MOD] tag).
            if (instance != null)
            {
                instance.isAlteringGameplay = false;
            }

            string loadErr;
            Config = DreamSightConfig.LoadFromFile(ConfigPath, out loadErr);
            RefreshParsedHotkeys();

            Loc.Initialize(DataFolder, delegate
            {
                return Config == null ? "auto" : Config.LanguageOverride;
            });

            VfxVariants = new VfxVariantManager(delegate { return Config; });
            VfxVariants.Initialize();

            string modPath = (mod != null && !string.IsNullOrEmpty(mod.path)) ? mod.path : string.Empty;
            AudioCoach = new AudioCoachService(this, delegate { return Config; }, DataFolder, modPath);
            AudioCoach.Initialize();

            CrisisMonitor = new CrisisMonitorService(delegate { return Config; }, AudioCoach);
            CrisisMonitor.Initialize();

            Perf = new RuntimePerfController(delegate { return Config; });
            Perf.Initialize();

            DamageNumbers = new DamageNumberRuntimeService(delegate { return Config; }, Perf);

            Cleanup = new ClientCleanupService(delegate { return Config; }, VfxVariants);
            Cleanup.Initialize();

            Patches = new PatchHost();
            int patchFailures = Patches.ApplyAll(harmony);

            Ui = new DreamSightUi(this);
            bool uiReady = Ui.Initialize();

            _roomLoadedHandler = OnRoomLoaded;
            EnsureZoneSubscription();

            RegisterConsoleCommand(typeof(ShapeOfDreamsDreamSight).GetMethod("CmdToggleWindow"), "sod_sight", "Toggle DreamSight Clarity & FPS dashboard.");
            RegisterConsoleCommand(typeof(ShapeOfDreamsDreamSight).GetMethod("CmdCyclePreset"), "sod_sight_preset", "Cycle DreamSight preset (Balanced / Co-op Chaos / Potato FPS).");
            RegisterConsoleCommand(typeof(ShapeOfDreamsDreamSight).GetMethod("CmdPerfDiagnostics"), "sod_sight_perf", "Toggle mini FPS overlay and log performance diagnostics.");
            RegisterConsoleCommand(typeof(ShapeOfDreamsDreamSight).GetMethod("CmdSaveConfig"), "sod_sight_save", "Save DreamSight configuration.");

            SetStatus(string.IsNullOrEmpty(loadErr)
                ? string.Format(Loc.T("{0} 纯客户端清晰度与帧率引擎已就绪（F3 打开）。", "{0} pure-client clarity & FPS engine ready (F3 to open)."), VersionText)
                : loadErr);

            Debug.Log(string.Format(
                "[ShapeOfDreamsDreamSight] {0} loaded (isAlteringGameplay=false). UI={1}, patchFailures={2}, lang={3}, keys={4}, compatTE={5}.",
                VersionText,
                uiReady ? "ready" : "failed",
                patchFailures,
                Loc.CurrentLanguage(),
                Loc.EmbeddedKeyCount,
                VfxVariants.TransparentEffectsDetected));
        }

        private void Update()
        {
            EnsureZoneSubscription();

            if (!IsTypingInInputField())
            {
                PollHotkeys();
            }

            if (VfxVariants != null) VfxVariants.Tick(Time.unscaledTime);
            if (CrisisMonitor != null) CrisisMonitor.Update();
            if (Perf != null) Perf.Update();
            if (Cleanup != null) Cleanup.Update(CrisisMonitor != null && CrisisMonitor.IsInCombat);
            if (Ui != null) Ui.Update();
        }

        private void LateUpdate()
        {
            if (DamageNumbers != null) DamageNumbers.LateUpdateFlush();
            if (Ui != null) Ui.LateUpdate();
        }

        private void OnDestroy()
        {
            // Unpatch first so no callback can invoke torn-down services or variants
            if (Patches != null) Patches.UnpatchAll();
            UnsubscribeZone();

            SaveConfigSilent();

            if (Config != null && (Config.DisableNonImportantVolumetricFog || Config.TrimTerrainFoliage))
            {
                PotatoSceneOptimizer.RestoreVanillaSceneQuality();
            }

            if (Ui != null) { Ui.Dispose(); Ui = null; }
            if (Cleanup != null) { Cleanup.Dispose(); Cleanup = null; }
            if (DamageNumbers != null) { DamageNumbers.Dispose(); DamageNumbers = null; }
            if (Perf != null) { Perf.Dispose(); Perf = null; }
            if (CrisisMonitor != null) { CrisisMonitor.Dispose(); CrisisMonitor = null; }
            if (AudioCoach != null) { AudioCoach.Dispose(); AudioCoach = null; }
            if (VfxVariants != null) { VfxVariants.Dispose(); VfxVariants = null; }

            if (Instance == this) Instance = null;
        }

        // Console command entrypoints (public instance methods required by DewMod RegisterConsoleCommand)
        public void CmdToggleWindow()
        {
            if (Ui != null) Ui.ToggleWindow();
        }

        public void CmdCyclePreset()
        {
            if (Config == null) return;
            DreamSightPreset next = DreamSightConfig.NextPreset(Config.ActivePreset);
            ApplyPreset(next);
        }

        public void CmdPerfDiagnostics()
        {
            if (Config != null)
            {
                Config.ShowMiniPerfPill = !Config.ShowMiniPerfPill;
            }
            string line = BuildPerfDiagnosticsLine();
            SetStatus(line);
            Debug.Log("[ShapeOfDreamsDreamSight] " + line);
            if (Ui != null) Ui.ShowToast(line, 3.0f);
        }

        public void CmdSaveConfig()
        {
            SaveConfig();
        }

        internal void ApplyPreset(DreamSightPreset preset)
        {
            if (Config == null) return;
            bool hadPotatoScene = Config.DisableNonImportantVolumetricFog || Config.TrimTerrainFoliage;
            DreamSightConfig.ApplyPreset(Config, preset);
            NotifySettingsEdited(true);

            if (Config.DisableNonImportantVolumetricFog) PotatoSceneOptimizer.ApplyFogPolicy(Config);
            if (Config.TrimTerrainFoliage) PotatoSceneOptimizer.ApplyTerrainFoliagePolicy(Config);
            if (hadPotatoScene && !Config.DisableNonImportantVolumetricFog && !Config.TrimTerrainFoliage)
            {
                PotatoSceneOptimizer.RestoreVanillaSceneQuality();
            }

            SaveConfigSilent();
            string msg = string.Format(Loc.T("已切换预设：{0}", "Preset applied: {0}"), GetPresetDisplayName(preset));
            SetStatus(msg);
            if (Ui != null) Ui.ShowToast(msg, 2.2f);
        }

        internal void NotifySettingsEdited(bool requiresVariantRebuild)
        {
            if (Config != null) Config.Sanitize();
            RefreshParsedHotkeys();
            if (Cleanup != null) Cleanup.ApplyTimeoutConfig();
            if (requiresVariantRebuild && VfxVariants != null)
            {
                VfxVariants.ScheduleRebuild();
            }
        }

        internal void SaveConfig()
        {
            string err;
            if (DreamSightConfig.SaveToFile(ConfigPath, Config, out err))
            {
                SetStatus(Loc.T("设置已保存。", "Settings saved."));
            }
            else
            {
                SetStatus(Loc.T("保存设置失败：", "Failed to save settings: ") + err);
            }
        }

        internal void SetStatus(string text)
        {
            Status = text ?? string.Empty;
            if (Ui != null) Ui.NotifyStatusChanged();
        }

        internal string BuildPerfDiagnosticsLine()
        {
            PerfBudgetSnapshot snap = Perf != null ? Perf.CurrentSnapshot : default(PerfBudgetSnapshot);
            int fps = Math.Max(0, (int)Math.Round(snap.EmaFps));
            int poolCount = VfxVariants != null ? VfxVariants.GetPoolChildCount() : 0;
            int pendingMats = VfxVariants != null ? VfxVariants.Vault.PendingMaterialCount : 0;
            long culledFx = Perf != null ? Perf.CulledBurstFxCount : 0;
            long coalesced = DamageNumbers != null ? DamageNumbers.Coalescer.TotalCoalesced : 0;
            long swept = Cleanup != null ? Cleanup.SweptStuckVfxCount : 0;

            return string.Format(
                CultureInfo.InvariantCulture,
                "FPS:{0} | T{1} | Lights:{2} | Pool:{3} | Vault:{4} | CulledFX:{5} | Coalesced#:{6} | Swept:{7}",
                fps,
                (int)snap.Tier,
                Perf != null ? Perf.ActiveNonEnemyLightCount : 0,
                poolCount,
                pendingMats,
                culledFx,
                coalesced,
                swept);
        }

        private void PollHotkeys()
        {
            if (Config == null) return;
            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            if (_quickToggleKey != KeyCode.None && Input.GetKeyDown(_quickToggleKey) &&
                (!Config.QuickToggleRequiresShift || shiftHeld))
            {
                if (Config.QuickToggleRequiresShift || _quickToggleKey != _toggleWindowKey)
                {
                    Config.EnableVfxClarity = !Config.EnableVfxClarity;
                    NotifySettingsEdited(true);
                    string msg = Config.EnableVfxClarity
                        ? Loc.T("梦境明眸清晰度：已开启", "DreamSight Clarity: ON")
                        : Loc.T("梦境明眸清晰度：已暂停", "DreamSight Clarity: PAUSED");
                    SetStatus(msg);
                    if (Ui != null) Ui.ShowToast(msg, 2.0f);
                    return;
                }
            }

            if (_toggleWindowKey != KeyCode.None && Input.GetKeyDown(_toggleWindowKey) && !shiftHeld)
            {
                if (Ui != null) Ui.ToggleWindow();
            }
        }

        private void RefreshParsedHotkeys()
        {
            _toggleWindowKey = ParseKeyCode(Config != null ? Config.ToggleWindowKey : "F3", KeyCode.F3);
            _quickToggleKey = ParseKeyCode(Config != null ? Config.QuickToggleKey : "F3", KeyCode.F3);
        }

        private static KeyCode ParseKeyCode(string name, KeyCode fallback)
        {
            if (string.IsNullOrWhiteSpace(name)) return fallback;
            try
            {
                return (KeyCode)Enum.Parse(typeof(KeyCode), name.Trim(), true);
            }
            catch
            {
                return fallback;
            }
        }

        private void EnsureZoneSubscription()
        {
            ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
            if (ReferenceEquals(zm, _subscribedZoneManager)) return;

            UnsubscribeZone();
            _subscribedZoneManager = zm;
            if (_subscribedZoneManager != null)
            {
                if (_subscribedZoneManager.ClientEvent_OnRoomLoaded == null)
                {
                    _subscribedZoneManager.ClientEvent_OnRoomLoaded = new SafeAction<EventInfoLoadRoom>();
                }
                _subscribedZoneManager.ClientEvent_OnRoomLoaded.Add(_roomLoadedHandler);
            }
        }

        private void UnsubscribeZone()
        {
            if (_subscribedZoneManager == null) return;
            try
            {
                if (_subscribedZoneManager.ClientEvent_OnRoomLoaded != null)
                {
                    _subscribedZoneManager.ClientEvent_OnRoomLoaded.Remove(_roomLoadedHandler);
                }
            }
            catch { }
            _subscribedZoneManager = null;
        }

        private void OnRoomLoaded(EventInfoLoadRoom info)
        {
            if (VfxVariants != null) VfxVariants.NotifyRoomLoaded();
            if (Perf != null) Perf.NotifyRoomLoaded();
            if (DamageNumbers != null) DamageNumbers.NotifyRoomLoaded();
            if (Cleanup != null) Cleanup.NotifyRoomLoaded();
            if (Config != null)
            {
                if (Config.DisableNonImportantVolumetricFog) PotatoSceneOptimizer.ApplyFogPolicy(Config);
                if (Config.TrimTerrainFoliage) PotatoSceneOptimizer.ApplyTerrainFoliagePolicy(Config);
            }
        }

        private void SaveConfigSilent()
        {
            string err;
            DreamSightConfig.SaveToFile(ConfigPath, Config, out err);
        }

        private static bool IsTypingInInputField()
        {
            try
            {
                EventSystem es = EventSystem.current;
                if (es == null || es.currentSelectedGameObject == null) return false;
                if (es.currentSelectedGameObject.GetComponent<TMP_InputField>() != null) return true;
                if (es.currentSelectedGameObject.GetComponent<UnityEngine.UI.InputField>() != null) return true;
            }
            catch
            {
            }
            return false;
        }

        private static string GetPresetDisplayName(DreamSightPreset preset)
        {
            if (preset == DreamSightPreset.CoopChaos) return Loc.T("联机混战", "Co-op Chaos");
            if (preset == DreamSightPreset.PotatoFps) return Loc.T("极限帧率", "Potato / Endless FPS");
            return Loc.T("均衡清晰", "Balanced (Clarity)");
        }
    }
}
