using System;
using System.IO;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;
using ShapeOfDreamsStarChart.Core;
using ShapeOfDreamsStarChart.Lobby;
using ShapeOfDreamsStarChart.Patches;
using ShapeOfDreamsStarChart.Run;
using ShapeOfDreamsStarChart.UI;

namespace ShapeOfDreamsStarChart
{
    /// <summary>
    /// Mod 3: StarChart (星轨档案) — Pure Client-Side (isAlteringGameplay = false)
    /// Cross-Play &amp; Cross-Save Safe Meta-Loadout Presets, SC1-L/SC1-R Copy-Paste Build Codes,
    /// Mid-Run Party Constellation Overlay, Live Unlock / Way-of-Stars Tracker, and Career Archive.
    /// </summary>
    public sealed class ShapeOfDreamsStarChart : ModBehaviour
    {
        private const string DataFolderName = "ShapeOfDreamsStarChart";
        private const string ConfigFileName = "config.json";

        internal static ShapeOfDreamsStarChart Instance { get; private set; }

        internal ModConfig Config { get; private set; }
        internal PresetStore Presets { get; private set; }
        internal LobbyPresetService Lobby { get; private set; }
        internal RunArchiveService Archive { get; private set; }
        internal SecretAndUnlockTracker Unlocks { get; private set; }
        internal PatchHost Patches { get; private set; }
        internal MenuIntegration Menus { get; private set; }
        internal StarChartWindow Window { get; private set; }
        internal PinnedTrackerOverlay Overlay { get; private set; }

        internal string Status { get; private set; }
        internal int StatusVersion { get; private set; }

        private AchievementManager _boundAchManager;

        internal string DataFolder
        {
            get { return Path.Combine(Application.persistentDataPath, DataFolderName); }
        }

        private string ConfigPath
        {
            get { return Path.Combine(DataFolder, ConfigFileName); }
        }

        internal static string VersionText
        {
            get
            {
                Version v = typeof(ShapeOfDreamsStarChart).Assembly.GetName().Version;
                return "v" + v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        private void Awake()
        {
            Instance = this;

            // STRICT PURE CLIENT-SIDE GUARANTEE: Cross-Play safe, zero [MOD] lobby tag, zero gameplay mutation.
            if (instance != null)
            {
                instance.isAlteringGameplay = false;
            }

            Directory.CreateDirectory(DataFolder);
            Config = LoadConfig();
            Loc.Initialize(DataFolder, delegate { return Config == null ? "auto" : Config.LanguageOverride; });

            Presets = new PresetStore();
            Presets.BindDirectory(DataFolder);

            Lobby = new LobbyPresetService(Presets);

            RunHistoryStore historyStore = new RunHistoryStore();
            Archive = new RunArchiveService(historyStore);
            Archive.InitializeRoot(DataFolder);

            Unlocks = new SecretAndUnlockTracker(delegate { return Config; });
            if (!string.IsNullOrEmpty(Config.ActiveChecklistCode))
            {
                Unlocks.LoadPersistedChecklist(Config.ActiveChecklistCode);
            }

            Patches = new PatchHost("com.yemengqi.shapeofdreams.starchart");
            int failedPatches = Patches.InstallAll();

            Window = new StarChartWindow(this);
            Window.Initialize();

            Overlay = new PinnedTrackerOverlay(this);
            Overlay.Initialize();

            Menus = new MenuIntegration(this);
            Menus.Initialize();

            DewSave.onSettingsChanged += OnGameSettingsChanged;

            RegisterCommand("CmdToggleHub", "sod_starchart", "Toggle StarChart Hub window.");
            RegisterCommand("CmdToggleOverlay", "sod_starchart_overlay", "Toggle mid-run checklist & unlock tracker.");
            RegisterCommand("CmdExportCode", "sod_starchart_export", "Export SC1-L (Lobby) or SC1-R (Run) code to clipboard.");
            RegisterCommand("CmdExportCard", "sod_starchart_card", "Export localized Build Card to clipboard.");
            RegisterCommand("CmdImportCode", "sod_starchart_import", "Decode SC1 code (from argument or clipboard) and open diff.");
            RegisterCommand("CmdListPresets", "sod_starchart_presets", "Log saved StarChart presets.");
            RegisterCommand("CmdUndoApply", "sod_starchart_undo", "Revert last applied Lobby preset.");
            RegisterCommand("CmdSaveAll", "sod_starchart_save", "Save StarChart config and flush preset store.");

            if (Presets.RecoveredFromBackup)
            {
                SetStatus(Loc.T("检测到预设文件损坏，已从 .bak 自动恢复。", "Preset store recovered automatically from .bak backup."));
            }
            else
            {
                SetStatus(string.Format(Loc.T("星轨档案 {0} 已就绪（纯客户端 · 跨平台安全）。", "StarChart {0} ready (Pure Client · Cross-Play Safe)."), VersionText));
            }

            Debug.Log(string.Format(
                "[StarChart] {0} loaded. isAlteringGameplay=false, presets={1}, degradedPatches={2}, lang={3}, locKeys={4}.",
                VersionText,
                Presets.Count,
                failedPatches,
                Loc.CurrentLanguage(),
                Loc.EmbeddedKeyCount));
        }

        private void Update()
        {
            if (Archive != null) Archive.EnsureBoundToCurrentProfile();
            BindAchievementEventsIfNeeded();

            bool blockHotkeys = (Window != null && Window.IsCapturingHotkey) || UiPrimitives.IsTypingInInputField();
            if (!blockHotkeys && Config != null && Config.ToggleHubKey != KeyCode.None)
            {
                if (Input.GetKeyDown(Config.ToggleHubKey))
                {
                    bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                    if (shift)
                    {
                        if (Overlay != null) Overlay.Toggle();
                    }
                    else
                    {
                        if (Window != null) Window.Toggle();
                    }
                }
            }

            if (Unlocks != null) Unlocks.Tick();
            if (Menus != null) Menus.Tick();
            if (Window != null) Window.Tick();
            if (Overlay != null) Overlay.Tick();
        }

        private void OnDestroy()
        {
            DewSave.onSettingsChanged -= OnGameSettingsChanged;
            UnbindAchievementEvents();

            SaveConfigSilent();
            if (Menus != null) Menus.Dispose();
            if (Overlay != null) Overlay.Dispose();
            if (Window != null) Window.Dispose();
            if (Archive != null) Archive.Dispose();
            if (Presets != null) Presets.Dispose();
            if (Patches != null) Patches.Dispose();
            UiIconCache.Clear();
            UiPrimitives.DisposeOwnedAssets();

            if (Instance == this) Instance = null;
            Debug.Log("[StarChart] Unloaded cleanly.");
        }

        public void CmdToggleHub()
        {
            if (Window != null) Window.Toggle();
        }

        public void CmdToggleOverlay()
        {
            if (Overlay != null) Overlay.Toggle();
        }

        public void CmdExportCode()
        {
            string code;
            if (StarChartBuildInterop.TryExportCurrentRunCode(out code) ||
                StarChartBuildInterop.TryExportCurrentLobbyCode(out code))
            {
                bool copied = ReflectionHelper.CopyToClipboard(code);
                Debug.Log("[StarChart] Exported code: " + code);
                SetStatus(copied
                    ? Loc.T("已导出并复制构筑代码到剪贴板。", "Exported & copied build code to clipboard.")
                    : Loc.T("已生成构筑代码（见控制台日志）。", "Generated build code (see console log)."));
                return;
            }
            SetStatus(Loc.T("当前不在大厅或对局中，无法导出。", "Enter Lobby or an active run to export."));
        }

        public void CmdExportCard()
        {
            BuildCardFormat fmt = Config != null ? Config.DefaultCardFormat : BuildCardFormat.Plain;
            RunSnapshotData run = MidRunBuildInspector.CaptureLocalRunSnapshot();
            if (run != null)
            {
                string code = BuildCodeCodec.EncodeRunSnapshot(run);
                string card = BuildCardFormatter.FormatRunCard(run, code, fmt, GameLocalizationBridge.Shared, GameLocalizationBridge.CreateLocalizedCardLabels());
                ReflectionHelper.CopyToClipboard(card);
                SetStatus(Loc.T("已复制当前单局多语言图文构筑卡。", "Copied localized run Build Card."));
                return;
            }
            bool incCos = Config != null && Config.IncludeCosmeticsOnExport;
            LobbyPresetData preset = Lobby != null ? Lobby.CaptureCurrentLobbyPreset(string.Empty, incCos) : null;
            if (preset != null)
            {
                string code = BuildCodeCodec.EncodeLobbyPreset(preset, incCos);
                string card = BuildCardFormatter.FormatLobbyCard(preset, code, fmt, GameLocalizationBridge.Shared, GameLocalizationBridge.CreateLocalizedCardLabels());
                ReflectionHelper.CopyToClipboard(card);
                SetStatus(Loc.T("已复制当前大厅多语言图文构筑卡。", "Copied localized Lobby Build Card."));
                return;
            }
            SetStatus(Loc.T("当前不在大厅或对局中，无法生成构筑卡。", "Enter Lobby or an active run to export Build Card."));
        }

        public void CmdImportCode(string rawCode)
        {
            string input = rawCode;
            if (string.IsNullOrWhiteSpace(input))
            {
                ReflectionHelper.TryReadClipboard(out input);
            }
            if (Window != null)
            {
                Window.OpenImportWithRawText(input ?? string.Empty);
            }
        }

        public void CmdListPresets()
        {
            if (Presets == null) return;
            System.Collections.Generic.List<LobbyPresetData> list = Presets.GetAllSnapshot(string.Empty, string.Empty, string.Empty);
            Debug.Log("[StarChart] Saved presets: " + list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                Debug.Log("  " + i + ": " + list[i].Name + " [" + list[i].HeroKey + "]");
            }
        }

        public void CmdUndoApply()
        {
            if (Lobby != null)
            {
                Lobby.BeginUndoLastApply(this, delegate(bool ok, string msg) { SetStatus(msg); });
            }
        }

        public void CmdSaveAll()
        {
            SaveConfig();
            if (Presets != null) Presets.Flush(2000);
        }

        internal void SetStatus(string msg)
        {
            Status = msg ?? string.Empty;
            StatusVersion++;
            if (Window != null) Window.MarkDirty();
        }

        internal void NotifyLobbyLoadoutChanged(int slotIndex)
        {
            if (Window != null && Window.IsOpen) Window.MarkDirty();
        }

        internal void SaveConfig()
        {
            SaveConfigSilent();
            SetStatus(Loc.T("设置已保存。", "Settings saved."));
        }

        internal void SaveConfigSilent()
        {
            if (Config == null) return;
            try
            {
                Directory.CreateDirectory(DataFolder);
                string tmp = ConfigPath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(Config, Formatting.Indented), new UTF8Encoding(false));
                if (File.Exists(ConfigPath)) File.Delete(ConfigPath);
                File.Move(tmp, ConfigPath);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[StarChart] Failed to save config: " + ex.Message);
            }
        }

        internal void ReloadLocalizationOverrides()
        {
            Loc.ReloadExternalOverrides();
            RefreshAllLocalization();
            if (!string.IsNullOrEmpty(Loc.LastOverrideError))
            {
                SetStatus(Loc.T("外置语言覆写解析出错：", "Localization override error: ") + Loc.LastOverrideError);
            }
            else
            {
                SetStatus(string.Format(Loc.T("已重载语言覆写（共 {0} 条）。", "Reloaded localization overrides ({0} entries)."), Loc.ExternalOverrideCount));
            }
        }

        internal void RefreshAllLocalization()
        {
            UiPrimitives.EnsureFontFallbackOrder();
            if (Menus != null) Menus.RefreshLocalization();
            if (Window != null) Window.RefreshLocalization();
            if (Overlay != null) Overlay.RefreshLocalization();
        }

        private void OnGameSettingsChanged()
        {
            RefreshAllLocalization();
        }

        private void BindAchievementEventsIfNeeded()
        {
            AchievementManager cur = ManagerBase<AchievementManager>.softInstance;
            if (ReferenceEquals(cur, _boundAchManager)) return;
            UnbindAchievementEvents();
            _boundAchManager = cur;
            if (_boundAchManager != null)
            {
                _boundAchManager.LocalClientEvent_OnAchievementComplete += OnAchievementCompleted;
                if (Unlocks != null) Unlocks.ResetRunSession();
            }
        }

        private void UnbindAchievementEvents()
        {
            if (_boundAchManager != null)
            {
                try { _boundAchManager.LocalClientEvent_OnAchievementComplete -= OnAchievementCompleted; } catch { }
                _boundAchManager = null;
            }
        }

        private void OnAchievementCompleted(Type achType)
        {
            if (Unlocks != null) Unlocks.NotifyAchievementCompleted(achType);
        }

        private ModConfig LoadConfig()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    string json = File.ReadAllText(ConfigPath, Encoding.UTF8);
                    ModConfig parsed = JsonConvert.DeserializeObject<ModConfig>(json);
                    if (parsed != null)
                    {
                        parsed.Normalize();
                        return parsed;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[StarChart] Config parse failed, using defaults: " + ex.Message);
            }
            ModConfig def = new ModConfig();
            def.Normalize();
            return def;
        }

        private void RegisterCommand(string methodName, string commandName, string description)
        {
            MethodInfo mi = typeof(ShapeOfDreamsStarChart).GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance);
            if (mi != null)
            {
                RegisterConsoleCommand(mi, commandName, description);
            }
        }
    }
}
