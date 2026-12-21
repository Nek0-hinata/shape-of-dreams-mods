# Dreamtrace — Save Manager

**梦痕档案：把每一段旅程，留在梦醒之前。**

Local multi-slot saves, stage snapshots, and guarded session recovery for Shape of Dreams.

## 1.4.4 — Native room-entry checkpoints / 原生关卡入口存档

Stage auto-save now freezes the game's own transition checkpoint and archives it after loading finishes. It keeps the previous room's collected items and the native next-room settings. Unvisited rooms remain unvisited, so the loader can spawn combat, bosses and exits normally. No live combat-room snapshot is substituted. If that native checkpoint is unavailable, the stage save fails explicitly instead of creating an unsafe replacement.

过关自动存档改为保留游戏原生的切关存档，加载完成后再归档。它保留上一关已经拾取的物品与下一关的原生加载设置，不再把未打完的房间写成已访问房间，避免恢复时被直接判为已通关。缺少原生入口数据时明确跳过，不用不安全的快照替代。

F5, manual and timed snapshots now obey the game's mid-run eligibility check: the room must be cleared and temporary save locks must be released. Timed saves wait while unsafe. Entry saves resume before new-room events; items collected later in that room require a later save. Existing damaged stage archives are preserved, but missing historical contents cannot be reconstructed by this update.

F5、手动和定时快照遵守游戏的安全保存条件：房间已通关且临时存档锁已解除。定时保存会等待安全状态。入口档回到新房间事件开始前，本关后来取得的物品需要后续存档。旧的异常过关档会保留，但更新无法补回原本未保存的历史内容。

Status-effect HUD cleanup now returns items to the game's pool and unregisters destroyed icons from logic updates. This addresses the repeated destroyed-icon exception found in the reported session. The title/ESC window caching from 1.4.3 is retained. All co-op participants should use 1.4.4 and restart after updating.

状态图标清理改用游戏的对象回收机制，并移除已销毁图标的更新注册，修复此次日志中反复刷出的图标异常。保留 1.4.3 的窗口缓存优化。联机全员应使用 1.4.4，更新后重启。

Validation uses copies of the reported two-player archives, the installed game assemblies, the actual production checkpoint/archive pipeline and native room-classification callback in isolated Unity. Full boss/exit gameplay and teammate reconnect behavior still require a live run. See `qa/VALIDATION-1.4.4.txt`. Earlier release notes below describe historical behavior; the safe-save rules above take precedence.

验证使用问题双人存档的副本、当前游戏程序集、实际入口捕获/归档流程及隔离 Unity 内的原生房间分类回调。完整 Boss、出口和队友重连仍需实机对局验证，详见 `qa/VALIDATION-1.4.4.txt`。以下旧版本说明为历史记录，以本节安全保存规则为准。

## 1.4.3 — Faster repeated opening / 优化反复打开的卡顿

The manager keeps its native window and save rows for reuse. Unchanged manifests and localized summaries stay cached; changed metadata or Continue files invalidate the cache, and Refresh forces a fresh disk read. Hidden pages stop refreshing, section switches avoid duplicate refreshes, and list layout work stays within the list. First opening still creates the UI.

管理器会保留原生窗口和存档按钮供下次复用。未变化的清单与本地化摘要使用缓存；清单或 Continue 文件变化后缓存失效，点击“刷新”强制重读。隐藏页面暂停刷新，页签切换避免重复刷新，列表布局只刷新自身。首次打开仍需创建界面。

185 checks pass, including 34 isolated Unity runtime checks for actual production window reuse, search/selection, file-change detection, legacy identity, language changes, settings discard, backdrop removal and disposal. With 30 synthetic saves (256 KiB each), repeated-open median time was 125.848 ms in 1.4.2 and 0.767 ms in 1.4.3. Minimal widget prefabs and headless Unity make this a regression benchmark, not a promised in-game frame time. See `qa/VALIDATION-1.4.3.txt`.

共 185 项检查通过，其中 34 项隔离 Unity 检查覆盖实际窗口复用、搜索与选择、文件变化、旧档身份、切换语言、放弃未应用设置、遮罩移除和资源释放。30 个测试存档（每个 256 KiB）下，反复打开中位数从 1.4.2 的 125.848 毫秒降为 1.4.3 的 0.767 毫秒。测试使用简化控件和无画面 Unity，用于比较回归，不代表游戏内帧耗时承诺。详见 `qa/VALIDATION-1.4.3.txt`。

Metadata, assembly and party negotiation versions are 1.4.3; every co-op participant must update together. Chinese/English descriptions share `workshop/description-1.4.3.json`. The three gallery images are actual game screenshots.

模组、程序集与队伍协商版本统一为 1.4.3，联机全员须一起更新。中英文简介来自 `workshop/description-1.4.3.json`，三张展示图为实际游戏截图。

## 1.4.2 — Current-game compatibility fix

Fixed initialization failing on `r.1.4.0.13_s` after the game renamed the status-icon argument from `obj` to `effect`. The production patch now binds by argument position. Mod metadata, assembly versions and the connected-recovery version are all `1.4.2`; every co-op participant must update together.

The old DLL reproduces the exact failure in isolated Unity. The fixed DLL installs all production patches and passes the official Continue/title-entry checks. Storage, party protocol, stage saving, restore modes, compiled contracts, snapshot data and language checks also pass. These checks do not establish full multiplayer or cross-mod gameplay compatibility. See `qa/VALIDATION-1.4.2.txt`.

Chinese and English Workshop and in-game descriptions are generated from the same paired source in `workshop/description-1.4.2.json`. Three actual game screenshots replaced the previous illustrations after publication.

### 中文

修复游戏 `r.1.4.0.13_s` 改名状态图标接口参数导致的初始化失败，补丁改为按参数位置绑定。模组、程序集和联机恢复版本统一为 `1.4.2`，联机玩家须一起更新。

隔离 Unity 中，旧 DLL 复现原错误，新 DLL 的全部补丁和官方继续游戏/标题菜单检查通过；存档、队伍协调、过关保存、恢复模式、编译流程、快照和语言检查也通过。完整多人对局与其他模组组合仍需实测。中英文简介逐项对应，发布后以三张真实游戏截图替换原示意图。

## 1.4.0 — Complete snapshots and title-menu recovery (preview)

New snapshots capture the current room before serializing the game, verify every connected participant has complete hero/inventory data, and reject serialization errors. Set as Continue immediately refreshes the official title button, including a button the game previously hid. The title menu now also includes Save Manager.

Both in-game restore choices keep the existing network session and player identities. All participants must enable **the same current Dreamtrace version**, and the connected party must exactly match the players recorded in the save. Open **主菜单 / Esc → 存档管理 → 存档**, select a save, then choose either restore action on that same page.

- **保持连接并加载 / Restore Together**: rebuilds PlayGame with fresh game managers. This remains the default save-library action.
- **直接局内重载（旧版） / Direct Restore (Legacy)**: applies the save to the current game managers through the original ApplyGameData path. It does not restart the session or rebuild PlayGame; the game's persistence routine still reloads the target room. Existing manager and other-mod state can remain, so this option has its own confirmation. A scoped cleanup guard protects actors just restored from the save from the previous-room removal loop, and status-icon repair still runs afterward. Other state/reward compatibility remains subject to gameplay testing.

Both choices validate the save, create a fresh safety backup, coordinate the same-version party, pause save writes during recovery, and rebuild the automatic-save baseline after success. They do not automatically fall back to each other. If the installed game's cleanup code is incompatible with the direct-mode protection, direct restore is refused before modifying progress.

For Restore Together, the manager checks everyone's version and readiness before touching the world, creates a fresh safety backup, then waits for every client to discard the old game scene. It preserves `NetworkLogicPackage`, the transport connections and the `DewPlayer` objects, loads a fresh `PlayGame` through the official network scene loader, and lets the normal Continue initializer restore the save. The loading screen is released only after the requested data finishes restoring and every participant acknowledges the target room with the original player identities. Direct mode uses separate preparation/commit commands and retains the original game package on every client.

Missing or mismatched versions cancel preparation. A failure after scene teardown keeps save writes blocked and preserves the safety backup. There is no automatic session-restart fallback. Return to the title screen deliberately to recover a safety backup if the scene cannot recover.

This is a preview build: compilation, protocol unit checks and compiled-flow checks pass; a real multi-client gameplay test has not yet been completed. Other mods that depend on game-manager teardown/startup still require compatibility testing.

Full scene rebuilding requires a current-room snapshot. Some old archives omitted that room entirely; they remain available through Continue or the explicit legacy direct option, but their missing historical room contents cannot be reconstructed. The UI reports this instead of claiming a complete rebuild. Both restore modes now observe official persistence errors and verify the restored party, currency, inventory and upgrade progress before declaring success.

## Controls

- `F5`: create a quick snapshot.
- `F8`: outside a running session, set the newest snapshot for the current profile as Continue.
- Title screen or `Esc`: choose **存档管理 / Save Manager**.
- `F9`: open or close the save manager directly.

The console commands are `sod_save`, `sod_save_named`, `sod_load_latest`, `sod_saves`, and `sod_autosave`.

## UI

**存档管理 / Save Manager** is available from both the title and pause menus. It opens a dedicated window instead of injecting another Settings category, avoiding the Settings container's layout compression. `F9` opens the same window.

The window is built from the game's `DewGUI` controls so its frame, typography, buttons, focus feedback, sounds, and controller behavior remain consistent with the surrounding menus. The layout uses compact one-line labels, bounded auto-sizing, and separate primary/destructive action rows so Chinese and English text do not collide at normal UI scales.

The window is split into three sections:

- **存档**: quick save, manual naming/tagging, native filtering, slot selection, Continue activation, in-game load, and delete.
- **自动存档**: stage-change saves, optional timed fallback, per-run limits, backup limits, and cleanup actions. Changes are saved with the page's **应用 / Apply** button.
- **更多工具**: additional recovery explanations and guarded mod reload. Both restore modes, Continue, protection and deletion are already available on the Saves page.

Destructive or risky actions use a modal confirmation window instead of confirmation checkboxes.

The interface follows the game's language and currently provides complete Simplified Chinese and English text. Unsupported languages fall back to English. Because the UI now comes from game resources rather than a custom rendered skin, it inherits the current game fonts, scaling, button effects, and controller focus behavior.

## Auto-save

Stage tracking checks completed room transitions every frame as well as through the game's callbacks. Returning to the menu and choosing Continue, or completing an in-game restore, establishes a fresh baseline; the next normal advance saves again without a post-load time blackout. Zone identity and transition identity prevent reused node numbers from hiding a stage. Failed snapshots retry twice at five-second intervals while still in the same room; a persistent failure is reported and does not disable future stage saves. Startup configuration follows the active save directory once it becomes available, without overwriting that directory's existing settings with temporary defaults.

Open **Esc → 存档管理 → 自动存档**:

- **每次进入下一节点并完成加载后，自动保存一次** is enabled by default. The first scene in a run only establishes a baseline, and loading from a save does not count as clearing a stage.
- **同时启用按分钟自动保存** is an optional fallback. The timer advances only while a host run is active and stops at the title screen.
- **当前局自动档上限** is applied separately to each `runId`. Only that run's oldest automatic slots are rotated; manual slots and other runs are never removed.
- **安全备份上限** prevents restore backups from growing forever.
- Settings are persisted to `config.json` next to the slots.
- Console command `sod_autosave` toggles the optional timed fallback; stage-change saving is configured in the UI.

## Recommended Flow

Use the mod as a save warehouse. Save your solo run as a `Solo` slot, play a public/co-op lobby, then save that run as a `Coop` slot. To switch, first return to the title screen, select a slot belonging to the current profile, choose `Set as Continue`, then press Continue. During a run, use `In-game Load`; ordinary Continue activation is blocked because leaving the run can overwrite it.

## 1.1.0 — Recovery and protection

- Select **Safety Backups / 安全备份** in the save filter to restore a snapshot created before an earlier load. Restoring a backup first creates another safety backup. Only Continue is restored; account unlocks, settings and total statistics are not rolled back.
- Use **Protect Save / 保护存档** to keep an important snapshot. Protected saves are excluded from automatic rotation and bulk cleanup, and must be unprotected before deletion. The per-run limit counts unprotected automatic saves; protected saves may exceed that limit.
- Search saves by name or tag. Filters also include protected saves. List refresh preserves scroll position and controller focus.
- Confirmations apply to the exact save named in the dialog, with Cancel focused first. Closing with unapplied settings offers a discard confirmation.
- New snapshots record a SHA-256 digest. Restore validates the recorded file, digest, game compatibility and profile before writing. Atomic replacement and a fresh safety backup protect the previous Continue data. Existing unambiguous slots remain readable without requiring a hash; ambiguous legacy slots are skipped instead of guessing a profile.
- Saves are blocked during room transitions, session restart, and non-host sessions. The actual disk contents are checked because the game's save API can log an error without throwing it to the mod.

Automated checks: run `qa/run-regressions.ps1` and `qa/run-data-regressions.ps1` (PowerShell 7). See `qa/VALIDATION-1.4.0.md` for isolated Unity reproduction and test limits. These cover file I/O and compiled control-flow contracts; they do not replace in-game testing of stage events, co-op reconnects, room rewards, or visual/controller behavior.

## How It Works

The mod uses the game's own `DewSave`, `GameManager`, and `DewPersistence` APIs. A snapshot first asks the running game to serialize the current run into the active `r_continue*.json`, then copies the top-level `QuickSave` JSON/VDF files into:

`QuickSave/ShapeOfDreamsSaveManager/Slots/<timestamp>/`

Loading a snapshot first creates a safety backup in:

`QuickSave/ShapeOfDreamsSaveManager/SafetyBackups/<timestamp>/`

Then it restores the chosen `r_continue*.json`. In-game restoration uses the connected scene workflow described above. The old room is unloaded before the new game's Continue initializer creates restored actors, avoiding the previous ordering in which old room generators could act on newly restored rewards. Actual Well/Maw behavior still needs a gameplay regression pass. The manager rebuilds its stage-tracking baseline after the restored room finishes loading, so recovery does not count as clearing a stage.

The mod tools include:

- Reload all active mods by calling the game's mod reload entry point when available.

## Build

Run:

```powershell
.\build.ps1
```

The output DLL is:

`bin/Release/ShapeOfDreamsSaveManager.dll`

## Install Locally

Copy this project folder into the game's `Mods` folder, or keep it in a workshop upload folder with the same structure:

```text
ShapeOfDreamsSaveManager/
  about/metadata.json
  about/description.txt
  about/changelog.txt
  about/icon.png
  about/preview.png
  bin/Release/ShapeOfDreamsSaveManager.dll
```

Enable Developer Mode in the game, open the built-in Mods screen, and load the mod. The game's official docs say loaded DLLs are listed in `metadata.json` under `assemblies`, and `ModBehaviour` classes are used as the mod lifecycle entry point.
