# 梦痕档案 · 存档管理器 / Dreamtrace — Save Manager (v2.1.0)

**把每一段旅程，留在梦醒之前。**

Native save manager and party-wipe recovery companion for *Shape of Dreams*: zero-AssetBundle procedural UI, CSOL-style **10-second Party Wipe Continue Vote & Auto-Rollback** with bundled CC0 countdown audio, custom `.mp3`/`.wav`/`.ogg` audio drop-in overrides, and unmodded co-op chat voting, single-index GZip-compressed `.dtz` archives with SHA-256 verification, pure in-memory capture with background async I/O, 4 capability-isolated Harmony patch groups, and **100% native session recovery** (`DewNetworkManager.RestartSession()` → `PlayLobby` → `LoadSceneAsync("PlayGame")` → `DewPersistence.ApplyGameData()`).

- **Steam Workshop**: <https://steamcommunity.com/sharedfiles/filedetails/?id=3725891664> (`3725891664`)
- **Mod ID**: `com.yemengqi.shapeofdreams.savemanager`
- **Target Runtime**: *Shape of Dreams* (Unity 6000 / Mono, C# 5.0 via `.NET Framework 4.x csc.exe`)

## Key Capabilities

- **Party Wipe Auto-Rollback & 10s Continue Vote (v2.1, Off by Default)**: Opt in anytime under **Auto-save → Wipe Recovery & Vote (`自动存档 → 团灭回滚与投票重来`)**. When enabled, intercepts full party wipes before game-over conclusion with a dramatic 10-second countdown HUD, bundled CC0 countdown BGM, and crisp retry confirmation chime. Hosts customize mode (`Off` [default] / `Continue Vote` / `Auto-Rollback`), countdown duration (`5–30s`), auto-rollback delay (`0–10s`), vote pass threshold (`Any 1` / `50%` / `67%` / `100%` / custom %), target save preference (`Latest` vs `Stage Entry`), and independent Music & SFX switches — plus instant Settings preview! Players can drop their own `.mp3` / `.wav` / `.ogg` cues into `QuickSave/Dreamtrace/audio/` to override any sound permanently across mod updates. Unmodded co-op teammates vote directly in chat (`1` / `retry` / `重来` or `0` / `no` / `放弃`).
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
│   └── AssemblyInfo.cs           # v2.1.0.0 assembly metadata
├── Core/                         # Pure C# (zero Unity/Dew/Harmony dependencies)
│   ├── ArchiveCodec.cs           # Atomic writes, GZip (.dtz), SHA-256 verification
│   ├── ArchiveStore.cs           # Single index.json, per-run retention, export/import
│   ├── BackgroundWriteQueue.cs   # Deterministic single-worker FIFO async I/O queue
│   ├── I18n.cs                   # Embedded semantic-key ZH/EN lookup & formatters
│   ├── RecoveryPlan.cs           # Pure-C# LobbyRejoinTracker for peer rejoin gating
│   ├── SaveModels.cs             # SlotRecord, ArchiveEnvelope, SaveIndex, ManagerConfig
│   ├── SnapshotValidator.cs      # StageEntry / MidRun / Roster validation rules
│   └── WipeVoteSession.cs        # Pure-C# wipe countdown, vote thresholds & chat parser
├── Capture/
│   ├── CapturePatches.cs         # SaveContinueData, InvokeOnRoomLoaded, GameManager.OnStart
│   ├── GameDataAdapter.cs        # Direct GameData projection & zero-I/O metadata extraction
│   └── SnapshotCaptureService.cs # In-memory mid-run capture & native stage-entry observer
├── Recovery/
│   ├── ContinueProfileBridge.cs  # Safe official Continue sync & run achievement merge
│   ├── RecoveryPatches.cs        # Minimal hooks (Start, ApplyGameData, shutdown save guards)
│   ├── SessionRecoveryService.cs # Title Play Now, Lobby launch, native RestartSession flow
│   ├── WipeAudioPlayer.cs        # Bundled CC0 + user-override (.ogg/.wav/.mp3) audio loader
│   ├── WipeRecoveryPatches.cs    # CheckGameOver Prefix & co-op chat vote bridge
│   └── WipeRecoveryService.cs    # Host/client wipe session orchestration & settings preview
├── Patches/
│   └── PatchHost.cs              # 4 capability-isolated patch groups (never calls PatchAll)
├── UI/
│   ├── UiTheme.cs                # Palette, native fonts, procedural 9-slice sprites & hero cache
│   ├── UiPrimitives.cs           # Zero-bloat UGUI controls (buttons, switches, steppers, inputs)
│   ├── ModalDialogHost.cs        # Confirmation, Rename, Create Save & Import .dtz modals
│   ├── SaveManagerWindow.cs      # Responsive window shell, tabs, status bar & ESC stack
│   ├── SavesBrowserView.cs       # Context toolbar, Lobby wait banner, filters & pooled save list
│   ├── DetailInspectorView.cs    # 2x2 metrics, integrity strip, party build cards & action dock
│   ├── AutoSaveSettingsView.cs   # Live telemetry, auto-save cards & Wipe Recovery host settings
│   ├── ToolsHealthView.cs        # 4-capability patch health, hotkeys, storage & maintenance
│   ├── WipeCountdownOverlay.cs   # CSOL-style 10-second party wipe countdown & party vote HUD
│   └── MenuInjection.cs          # Event-driven Start() injection into Title & ESC menus
├── audio/
│   ├── countdown-bgm.*           # Bundled CC0 countdown BGM & tick/vote SFX cues (7 total)
│   ├── CREDITS.txt               # CC0 source URLs & attribution records
│   └── README.txt                # Bilingual custom audio override guide
├── localization/
│   ├── zh-CN.json                # Embedded Simplified Chinese catalog
│   ├── en-US.json                # Embedded English catalog
│   └── README.md
├── tests/
│   ├── DreamtraceCoreTests.cs    # Pure-C# unit test suite (runs on Unity Mono)
│   └── run-tests.ps1             # Build + Core tests + Mono.CecilX contract audit
├── about/
│   ├── metadata.json             # Mod manifest (v2.1.0)
│   ├── publishedfileid.txt       # Pinned Steam Workshop ID (3725891664)
│   ├── description.txt           # Generated plain-text in-game description
│   ├── changelog.txt             # Release changelog
│   ├── icon.png / preview.png    # Mod icon & preview artwork
│   └── screenshots/              # Clean in-game PNG captures
└── workshop/
    ├── description.json          # Paired ZH/EN Workshop copy source
    ├── BuildDescription.ps1      # Parity & < 8000-byte generator
    ├── description.bbcode.txt    # Generated Steam Workshop BBCode
    ├── release-note.txt          # Bilingual v2.1.0 Workshop changenote
    ├── PublishWorkshop.cs        # Self-contained Steamworks.NET updater (3725891664)
    ├── README.md                 # Workshop release runbook
    ├── cover.jpg                 # Steam Workshop cover (< 1 MB)
    └── gallery/                  # Steam Workshop showcase JPGs (< 1 MB each)
```

## Controls & Console Commands

- `F9`: Toggle Dreamtrace window (also accessible via **Save Manager / 存档管理** in Title & ESC menus)
- `F5`: Quick Save as host in a cleared room
- `F8`: On Title Screen, set newest save for the active profile as official Continue
- `R` / `N`: During Party Wipe countdown — vote **Continue** (`R`) / **Give Up** (`N`), or trigger/cancel **Auto-Rollback**
- `Esc`: Close active modal/window, or cancel an active Auto-Rollback countdown
- Unmodded co-op chat voting (during a wipe vote):
  - Continue: `1`, `r`, `y`, `yes`, `retry`, `continue`, `重来`, `继续`, `再来`, `复活`, `+1`
  - Give Up: `0`, `n`, `no`, `giveup`, `quit`, `放弃`, `算了`, `结算`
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
- `audio/` — Optional user drop-in audio overrides (`.ogg`, `.wav`, or `.mp3` named `countdown-bgm`, `tick-normal`, `tick-urgent`, `vote-continue`, `vote-giveup`, `vote-pass`, `vote-fail`; preserved across mod updates)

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
