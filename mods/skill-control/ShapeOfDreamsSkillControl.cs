using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ShapeOfDreamsSkillControl
{
    public sealed class ShapeOfDreamsSkillControl : ModBehaviour
    {
        private const string ConfigFolderName = "ShapeOfDreamsSkillControl";
        private const string ConfigFileName = "config.json";
        private const float ResetConfirmWindowSeconds = 3f;

        internal static ShapeOfDreamsSkillControl Instance { get; private set; }

        internal ModConfig Config { get; private set; }
        internal AutoCastController AutoCast { get; private set; }
        internal CombatLedger Combat { get; private set; }
        internal PredictionEngine Predictor { get; private set; }
        internal RunPersistence Persistence { get; private set; }
        internal CombatSyncService Sync { get; private set; }
        internal ModDiagnostics Diagnostics { get; private set; }
        internal ModUi Ui { get; private set; }
        internal string Status { get; private set; }

        private float _resetConfirmUntil;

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
                Version v = typeof(ShapeOfDreamsSkillControl).Assembly.GetName().Version;
                return "v" + v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        internal static Type[] GetAllPatchTypes()
        {
            List<Type> list = new List<Type>
            {
                // Skill Control
                typeof(BismuthAutoCastPatch),
                typeof(ParanoiaAutoCastPatch),
                typeof(AutoCastQueuePatch),
                typeof(MassCleanseInstancePatch),
                // Telemetry
                typeof(ActorDealDamagePatch),
                typeof(ProcessDealtDamagePhasePatch),
                typeof(ProcessReceivedDamagePhasePatch),
                typeof(FinalDamageDefensePatch),
                typeof(DamageOriginPatch),
                typeof(DealDamageEventPatch),
                typeof(ApplyElementalPatch),
                typeof(HeroKnockedOutPatch),
                typeof(HeroDeathPatch),
                typeof(DamageProcessorGroupPatch),
                typeof(AbilityCreateDamagePatch),
                typeof(SkillCreateDamagePatch),
                typeof(SummonCreateDamagePatch),
                typeof(DamageInstanceOnHitPatch),
                typeof(BasicAttackHitScalingPatch),
                typeof(CharcoalProjectileScalingPatch),
                typeof(GemGetValueScalingPatch),
                typeof(AbilityCastCompletePatch),
                typeof(HealEventPatch),
                typeof(ShieldEventPatch),
                typeof(RunStartedPatch),
                typeof(MapLoadedPatch),
                typeof(RoomLoadedPatch),
                typeof(LoadoutChangePatch),
                // Prediction & Unified Tooltip Hooks
                typeof(EditSkillShrineTooltipPatch),
                typeof(SkillDescriptionTooltipPatch),
                typeof(GemDescriptionTooltipPatch),
                typeof(ChaosItemTooltipPatch),
                typeof(CorruptedChaosItemTooltipPatch),
                typeof(InteractGemTooltipPatch),
            };

            Type[] extraTelemetry = global::ShapeOfDreamsSkillControl.Telemetry.TelemetryExtraPatches.GetPatchTypes();
            if (extraTelemetry != null && extraTelemetry.Length > 0)
            {
                HashSet<Type> seen = new HashSet<Type>(list);
                for (int i = 0; i < extraTelemetry.Length; i++)
                {
                    Type t = extraTelemetry[i];
                    if (t != null && seen.Add(t))
                    {
                        list.Add(t);
                    }
                }
            }
            return list.ToArray();
        }

        private void Awake()
        {
            Instance = this;
            if (instance != null) instance.isAlteringGameplay = true;

            Config = LoadConfig();
            Loc.Initialize(DataFolder, delegate { return Config == null ? "auto" : Config.LanguageOverride; });

            Diagnostics = new ModDiagnostics(DataFolder);
            Combat = new CombatLedger(delegate { return Config; });
            Predictor = new PredictionEngine(Combat);
            Persistence = new RunPersistence(Combat, SetStatus);
            AutoCast = new AutoCastController(delegate { return Config; }, SetStatus);
            Sync = new CombatSyncService(Combat, delegate { return Config; }, SetStatus, Diagnostics);
            Ui = new ModUi(this);

            TelemetryRuntime.Initialize(Combat, delegate { return Config; });
            RegisterConsoleCommand(typeof(ShapeOfDreamsSkillControl).GetMethod("CmdToggleWindow"), "sod_skill_control", "Toggle Skill Control & Combat Insight.");
            RegisterConsoleCommand(typeof(ShapeOfDreamsSkillControl).GetMethod("CmdResetStats"), "sod_skill_stats_reset", "Reset all combat insight counters.");
            RegisterConsoleCommand(typeof(ShapeOfDreamsSkillControl).GetMethod("CmdSaveConfig"), "sod_skill_control_save", "Save settings.");

            Status = string.Format(Loc.T("{0} 战斗遥测与反事实预测引擎已启动。", "{0} telemetry & counterfactual prediction engine ready."), VersionText);
            int failures = ApplyPatchesSafely();
            bool uiReady = Ui.Initialize();
            Debug.Log(string.Format(
                "[ShapeOfDreamsSkillControl] v{0} loaded. UI={1}, patchFailures={2}, lang={3}, keys={4}, game={5}, unity={6}.",
                typeof(ShapeOfDreamsSkillControl).Assembly.GetName().Version,
                uiReady ? "ready" : "failed",
                failures,
                Loc.CurrentLanguage(),
                Loc.EmbeddedKeyCount,
                Application.version,
                Application.unityVersion));
        }

        private void OnDestroy()
        {
            if (Ui != null) Ui.Dispose();
            if (Persistence != null) Persistence.Dispose();
            SaveConfig();
            if (Sync != null) Sync.Dispose();
            TelemetryRuntime.Shutdown();
            NativeExpressionEvaluator.ClearResourceCache();
            if (harmony != null) harmony.UnpatchAll(harmony.Id);
            if (Instance == this) Instance = null;
            if (Diagnostics != null) Diagnostics.Dispose();
        }

        private void Update()
        {
            bool blockHotkeys = (Ui != null && Ui.IsCapturingHotkey) || IsTypingInInputField();
            if (!blockHotkeys && Config != null)
            {
                if (Config.ToggleWindowKey != KeyCode.None && Input.GetKeyDown(Config.ToggleWindowKey))
                {
                    Ui.ToggleWindow();
                }
                if (Config.ResetStatsKey != KeyCode.None && Input.GetKeyDown(Config.ResetStatsKey))
                {
                    HandleResetHotkey();
                }
            }

            bool anyInCombat = IsAnyHeroInCombat();
            Combat.Tick(Time.time, anyInCombat);
            Persistence.Update();
            AutoCast.Update();
            Sync.Update();
            Diagnostics.Update();
            Ui.Update(anyInCombat);
        }

        private void HandleResetHotkey()
        {
            if (Config.ConfirmF6Reset && Time.unscaledTime > _resetConfirmUntil)
            {
                _resetConfirmUntil = Time.unscaledTime + ResetConfirmWindowSeconds;
                SetStatus(string.Format(
                    Loc.T("再次按下 {0}（3秒内）确认重置全部统计。", "Press {0} again within 3s to confirm reset."),
                    UiFactory.ShortKeyName(Config.ResetStatsKey)));
                return;
            }
            _resetConfirmUntil = 0f;
            ResetCombatStats();
        }

        public void CmdToggleWindow() { Ui.ToggleWindow(); }
        public void CmdResetStats() { ResetCombatStats(); }
        public void CmdSaveConfig() { SaveConfig(); }

        internal void ResetCombatStats()
        {
            _resetConfirmUntil = 0f;
            Combat.ResetAll();
            Sync.MarkDirty();
            Persistence.SaveSync();
            SetStatus(Loc.T("战斗统计已重置。", "Combat statistics reset."));
        }

        internal void NotifyRunStarted()
        {
            UiIconCache.Clear();
            Persistence.NotifyRunStarted();
            Sync.MarkDirty();
        }

        internal void NotifyMapLoaded()
        {
            Combat.ResetMap();
            Sync.MarkDirty();
            SetStatus(Loc.T("地图和房间统计已重置。", "Map and room stats reset."));
        }

        internal void NotifyRoomLoaded()
        {
            Combat.ResetRoom();
            Sync.MarkDirty();
            SetStatus(Loc.T("房间统计已重置。", "Room stats reset."));
        }

        internal void SaveConfig()
        {
            if (Config == null) return;
            try
            {
                Directory.CreateDirectory(DataFolder);
                File.WriteAllText(ConfigPath, JsonConvert.SerializeObject(Config, Formatting.Indented));
                SetStatus(Loc.T("设置已保存。", "Settings saved."));
            }
            catch (Exception ex)
            {
                SetStatus(Loc.T("保存设置失败：", "Failed to save settings: ") + ex.Message);
            }
        }

        internal void ReloadLocalizationOverrides()
        {
            string lang = Loc.ReloadExternalOverrides();
            if (Ui != null) Ui.ForceLocalizationRefresh();
            if (!string.IsNullOrEmpty(Loc.LastOverrideError))
            {
                SetStatus(string.Format(
                    Loc.T("语言包重载警告 ({0})：{1}", "Localization override warning ({0}): {1}"),
                    lang,
                    Loc.LastOverrideError));
            }
            else
            {
                SetStatus(string.Format(
                    Loc.T("已重载语言包 ({0})。", "Reloaded localization overrides ({0})."),
                    lang));
            }
        }

        internal void SetStatus(string value)
        {
            Status = value ?? string.Empty;
            if (Ui != null) Ui.NotifyStatusChanged();
        }

        private static bool IsTypingInInputField()
        {
            try
            {
                EventSystem es = EventSystem.current;
                if (es == null || es.currentSelectedGameObject == null) return false;
                return es.currentSelectedGameObject.GetComponent<TMP_InputField>() != null
                    || es.currentSelectedGameObject.GetComponent<UnityEngine.UI.InputField>() != null;
            }
            catch
            {
                return false;
            }
        }

        private ModConfig LoadConfig()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    ModConfig loaded = JsonConvert.DeserializeObject<ModConfig>(File.ReadAllText(ConfigPath));
                    if (loaded != null)
                    {
                        loaded.Normalize();
                        EnsureDistinctHotkeys(loaded);
                        return loaded;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSkillControl] Config load failed: " + ex.Message);
            }
            ModConfig defaults = new ModConfig();
            defaults.Normalize();
            EnsureDistinctHotkeys(defaults);
            return defaults;
        }

        private static void EnsureDistinctHotkeys(ModConfig cfg)
        {
            if (cfg == null) return;
            if (cfg.ToggleWindowKey != KeyCode.None && cfg.ToggleWindowKey == cfg.ResetStatsKey)
            {
                cfg.ResetStatsKey = cfg.ToggleWindowKey == KeyCode.F6 ? KeyCode.F10 : KeyCode.F6;
            }
        }

        private static bool IsAnyHeroInCombat()
        {
            try
            {
                if (DewPlayer.gamePlayers == null) return false;
                for (int i = 0; i < DewPlayer.gamePlayers.Count; i++)
                {
                    DewPlayer p = DewPlayer.gamePlayers[i];
                    if (p != null && p.hero != null && p.hero.isInCombat) return true;
                }
            }
            catch { }
            return false;
        }

        private int ApplyPatchesSafely()
        {
            Type[] patchTypes = GetAllPatchTypes();
            int failures = 0;
            for (int i = 0; i < patchTypes.Length; i++)
            {
                Type patchType = patchTypes[i];
                try
                {
                    harmony.CreateClassProcessor(patchType).Patch();
                }
                catch (Exception ex)
                {
                    failures++;
                    Debug.LogError(string.Format("[ShapeOfDreamsSkillControl] Patch {0} failed: {1}", patchType.Name, ex));
                }
            }
            return failures;
        }
    }
}
