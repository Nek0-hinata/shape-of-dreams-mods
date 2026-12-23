# 梦痕档案 · 存档管理器 / Dreamtrace — Save Manager (v2.0.0)

**把每一段旅程，留在梦醒之前。**

Clean-slate v2.0 native save manager for *Shape of Dreams*: zero-AssetBundle procedural UI, single-index GZip-compressed `.dtz` archives with SHA-256 verification, pure in-memory capture with background async I/O, 3 capability-isolated Harmony patch groups, and **100% native session recovery** (`DewNetworkManager.RestartSession()` → `PlayLobby` → `LoadSceneAsync("PlayGame")` → `DewPersistence.ApplyGameData()`).

- **Steam Workshop**: <https://steamcommunity.com/sharedfiles/filedetails/?id=3725891664> (`3725891664`)
- **Mod ID**: `com.yemengqi.shapeofdreams.savemanager`
- **Target Runtime**: *Shape of Dreams* (Unity 6000 / Mono, C# 5.0 via `.NET Framework 4.x csc.exe`)

## Key Capabilities

- **Zero-AssetBundle Procedural UI**: Responsive dark cosmic glass window anchored on `DewGUI.canvasTransform` using native `GlobalUIManager` SDF fonts and cached Hero portraits. Features 6 live-counted filter chips, instant search, collapsible Group-by-Run timelines, 2×2 metric tiles, color-coded party build cards, live 1Hz auto-save telemetry, and modal dialogs (Create Save with quick tag chips, Rename, Import `.dtz`, Confirm).
- **Compressed Single-File `.dtz` Archives**: Single `QuickSave/Dreamtrace/index.json` for zero-I/O UI browsing plus GZip-compressed `.dtz` archives (~8–11× smaller than raw JSON) with SHA-256 verification and export/import portability.
- **Non-Intrusive Capture**: Pure in-memory mid-run snapshots dispatched to a single-worker FIFO background I/O queue — never mutates `DewSave.profileContinue` or calls `DewSave.SaveProfileAll(true)`.
- **Automatic Protection**: Native stage-entry checkpoints on room advance (enabled by default), optional timed fallback in cleared rooms, pre-restore safety backups with 1-click Undo Last Restore, and per-run auto-rotation that never touches manual or protected saves.
- **100% Native Session Recovery**: Title Screen **Play Now** direct launch (without overwriting official Continue) or **Set as Continue**, PlayLobby direct host launch, and in-run `RestartSession` recovery supporting unmodded Steam/EOS teammates with zero client-mod requirement.
- **Bilingual In-Game Localization**: Embedded `zh-CN` and `en-US` catalogs that automatically follow the in-game language setting.

## Repository Layout

```text
mods/save-manager/
├── ShapeOfDreamsSaveManager.cs   # ModBehaviour bootstrapper, hotkeys & console commands
├── ShapeOfDreamsSaveManager.csproj
├── ShapeOfDreamsSaveManager.sln
├── build.ps1                     # Release build via Framework csc.exe
├── Properties/
│   └── AssemblyInfo.cs           # v2.0.0.0 assembly metadata
├── Core/                         # Pure C# (zero Unity/Dew/Harmony dependencies)
│   ├── ArchiveCodec.cs           # Atomic writes, GZip (.dtz), SHA-256 verification
│   ├── ArchiveStore.cs           # Single index.json, per-run retention, export/import
│   ├── BackgroundWriteQueue.cs   # Deterministic single-worker FIFO async I/O queue
│   ├── I18n.cs                   # Embedded semantic-key ZH/EN lookup & formatters
│   ├── RecoveryPlan.cs           # Pure-C# LobbyRejoinTracker for peer rejoin gating
│   ├── SaveModels.cs             # SlotRecord, ArchiveEnvelope, SaveIndex, ManagerConfig
│   └── SnapshotValidator.cs      # StageEntry / MidRun / Roster validation rules
├── Capture/
│   ├── CapturePatches.cs         # SaveContinueData, InvokeOnRoomLoaded, GameManager.OnStart
│   ├── GameDataAdapter.cs        # Direct GameData projection & zero-I/O metadata extraction
│   └── SnapshotCaptureService.cs # In-memory mid-run capture & native stage-entry observer
├── Recovery/
│   ├── ContinueProfileBridge.cs  # Safe official Continue sync & run achievement merge
│   ├── RecoveryPatches.cs        # Minimal hooks (Start, ApplyGameData, shutdown save guards)
│   └── SessionRecoveryService.cs # Title Play Now, Lobby launch, native RestartSession flow
├── Patches/
│   └── PatchHost.cs              # 3 capability-isolated patch groups (never calls PatchAll)
├── UI/
│   ├── UiTheme.cs                # Palette, native fonts, procedural 9-slice sprites & hero cache
│   ├── UiPrimitives.cs           # Zero-bloat UGUI controls (buttons, switches, steppers, inputs)
│   ├── ModalDialogHost.cs        # Confirmation, Rename, Create Save & Import .dtz modals
│   ├── SaveManagerWindow.cs      # Responsive window shell, tabs, status bar & ESC stack
│   ├── SavesBrowserView.cs       # Context toolbar, Lobby wait banner, filters & pooled save list
│   ├── DetailInspectorView.cs    # 2x2 metrics, integrity strip, party build cards & action dock
│   ├── AutoSaveSettingsView.cs   # Live telemetry banner, 3 settings cards & dirty-aware bar
│   ├── ToolsHealthView.cs        # 3-capability patch health, hotkeys, storage & maintenance
│   └── MenuInjection.cs          # Event-driven Start() injection into Title & ESC menus
├── localization/
│   ├── zh-CN.json                # Embedded Simplified Chinese catalog
│   ├── en-US.json                # Embedded English catalog
│   └── README.md
├── tests/
│   ├── DreamtraceCoreTests.cs    # Pure-C# unit test suite (runs on Unity Mono)
│   └── run-tests.ps1             # Build + Core tests + Mono.CecilX contract audit
├── about/
│   ├── metadata.json             # Mod manifest (v2.0.0)
│   ├── publishedfileid.txt       # Pinned Steam Workshop ID (3725891664)
│   ├── description.txt           # Generated plain-text in-game description
│   ├── changelog.txt             # Release changelog
│   ├── icon.png / preview.png    # Mod icon & preview artwork
│   └── screenshots/              # Clean in-game PNG captures
└── workshop/
    ├── description.json          # Paired ZH/EN Workshop copy source
    ├── BuildDescription.ps1      # Parity & < 8000-byte generator
    ├── description.bbcode.txt    # Generated Steam Workshop BBCode
    ├── release-note.txt          # Bilingual v2.0.0 Workshop changenote
    ├── PublishWorkshop.cs        # Self-contained Steamworks.NET updater (3725891664)
    ├── README.md                 # Workshop release runbook
    ├── cover.jpg                 # Steam Workshop cover (< 1 MB)
    └── gallery/                  # Steam Workshop showcase JPGs (< 1 MB each)
```

## Controls & Console Commands

- `F9`: Toggle Dreamtrace window (also accessible via **Save Manager / 存档管理** in Title & ESC menus)
- `F5`: Quick Save as host in a cleared room
- `F8`: On Title Screen, set newest save for the active profile as official Continue
- `Esc`: Close active modal or Dreamtrace window
- Console commands:
  - `sod_save` — Create a mid-run snapshot
  - `sod_save_named <name>` — Create a named mid-run snapshot
  - `sod_load_latest` — Set newest save as Continue on the Title Screen
  - `sod_saves` — Print indexed saves to the log
  - `sod_autosave` — Toggle timed auto-backup fallback
  - `sod_export_latest` — Export the newest non-backup save to `exports/`

## Local Archive Layout

Saves are stored under your game save directory in `QuickSave/Dreamtrace/`:

- `index.json` — Single metadata index powering zero-I/O UI browsing
- `config.json` — Auto-save, retention, and recovery preferences
- `archives/*.dtz` — GZip-compressed manual, quick, stage-entry, and timed saves
- `backups/*.dtz` — Automatic pre-restore safety backups (for 1-click Undo)
- `exports/*.dtz` — Exported portable archives ready for sharing or import

> Local `QuickSave/Dreamtrace/` files are not synced by Steam Cloud. Back up this folder or export `.dtz` files before migrating machines.

## Build, Test & Deploy

```powershell
# Build save-manager
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-all.ps1 -Mod save-manager

# Run full Core unit tests (Unity Mono) + compiled DLL & Mono.CecilX contract audit
powershell -NoProfile -ExecutionPolicy Bypass -File .\mods\save-manager\tests\run-tests.ps1

# Deploy locally to Steam Mods folder
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-local.ps1 -Mod save-manager
```

For Steam Workshop description regeneration and publication steps, see [workshop/README.md](workshop/README.md).
