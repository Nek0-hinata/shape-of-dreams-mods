# Dreamtrace — Save Manager / 梦痕档案 (v2.0.0)

**梦痕档案：把每一段旅程，留在梦醒之前。**

Clean-slate v2.0 architecture for Shape of Dreams: single-index compressed `.dtz` archives, pure in-memory capture with background async I/O, event-driven zero-AssetBundle native `DewGUI`, capability-isolated Harmony patching, and **100% native session recovery** (`DewNetworkManager.RestartSession()` → `PlayLobby` → `LoadSceneAsync("PlayGame")` → `DewPersistence.ApplyGameData()`).

## Architecture Overview

```text
mods/save-manager/
├── ShapeOfDreamsSaveManager.cs   # Thin ModBehaviour bootstrapper & console commands
├── Properties/AssemblyInfo.cs    # v2.0.0.0 assembly metadata
├── localization/
│   ├── zh-CN.json                # Embedded semantic-key Simplified Chinese catalog
│   └── en-US.json                # Embedded semantic-key English catalog
├── Core/                         # Pure C# (ZERO Unity/Dew/Harmony dependencies)
│   ├── SaveModels.cs             # SlotRecord, ArchiveEnvelope, SaveIndex, SessionRecoveryState
│   ├── I18n.cs                   # Zero-concat lookup, tag display, LocalizedText
│   ├── ArchiveCodec.cs           # Atomic writes, GZip (.dtz), SHA-256 verification
│   ├── BackgroundWriteQueue.cs   # Deterministic single-worker FIFO async I/O queue
│   ├── SnapshotValidator.cs      # Strongly-typed StageEntry/MidRun/Roster/Verify rules
│   ├── RecoveryPlan.cs           # Pure-C# LobbyRejoinTracker for peer rejoin gating
│   └── ArchiveStore.cs           # Single index.json + per-run retention + export/import
├── Capture/
│   ├── GameDataAdapter.cs        # Direct GameData access, GUID resolution, zero-I/O summaries
│   ├── SnapshotCaptureService.cs # In-memory mid-run capture & native stage-entry freeze
│   └── CapturePatches.cs         # SaveContinueData, InvokeOnRoomLoaded, GameManager.OnStart
├── Recovery/
│   ├── ContinueProfileBridge.cs  # Safe official Continue sync & run achievement merge
│   ├── SessionRecoveryService.cs # Title Play Now, Lobby restore, Native RestartSession recovery
│   └── RecoveryPatches.cs        # 4 minimal hooks (Start, ApplyGameData, 2 save guards)
├── Patches/
│   └── PatchHost.cs              # 3 capability-isolated patch groups (never calls PatchAll)
├── UI/
│   ├── MenuInjection.cs          # Event-driven Start() injection into ESC & Title menus
│   ├── NativeUiHelpers.cs        # Zero-AssetBundle DewGUI widget helpers
│   ├── SaveManagerWindow.cs      # Shell window, tab routing, dirty tracking, modal dialogs
│   ├── SavesTabView.cs           # Master-detail list, unified Restore, lobby Launch/Cancel bar
│   └── SettingsToolsView.cs      # Auto-save settings & 3-capability diagnostics
└── tests/
    ├── DreamtraceCoreTests.cs    # Pure-C# unit test suite
    └── run-tests.ps1             # Build + Unity Mono core tests + contract audit
```

## Why This Design Is Clean

- **Native Session Recovery (No Client Mod Required)**: Reuses the engine's own `RestartSession()` → `PlayLobby` → `LoadSceneAsync("PlayGame")` → `PlayGameManager.OnLateStartServer()` → `DewPersistence.ApplyGameData()` pipeline. Works with 100% unmodded Steam/EOS teammates. Zero `ChatManager` protocol smuggling, zero `UserCode_*` patches, zero IL transpilers, zero status-effect icon cleanup hacks.
- **Zero-I/O UI Rendering**: Single `QuickSave/Dreamtrace/index.json` stores invariant metadata keys (`heroType`, `zoneName`, `difficultyName`, player stats).
- **Compressed Single-File Archives (`.dtz`)**: GZip-compressed with SHA-256 verification (~11x smaller JSON on real saves).
- **Pure In-Memory Capture + Async Write Queue**: Mid-run snapshots never mutate `DewSave.profileContinue` or call `DewSave.SaveProfileAll(true)`.
- **3 Capability-Isolated Patch Groups**: `cap.stagecheckpoint`, `cap.sessionrecovery`, `cap.menuintegration`.
- **Zero Legacy Code Debt**: No v1.x files, no `LegacySlotImporter`, no `ProtocolBarrier`, no AssetBundle.

## Controls & Console Commands

- `F5`: Quick snapshot (when host & eligible for mid-run save)
- `F8`: On title screen, set newest save for current profile as Continue
- `F9`: Open/close Dreamtrace window (Title, Lobby, and ESC menus)
- Console: `sod_save`, `sod_save_named <name>`, `sod_load_latest`, `sod_saves`, `sod_autosave`, `sod_export_latest`

## Build & Verify

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\mods\save-manager\tests\run-tests.ps1
```
