# Mod Repository Conventions

本仓库统一管理《梦之形》（Shape of Dreams）多个 Mod。新增或重构 Mod 时请遵循以下约定。

## 1. 目录命名

- 所有 Mod 统一放在 `mods/<kebab-case-mod-name>/` 下（例如 `mods/skill-control/`、`mods/save-manager/`、`mods/dream-pact/`、`mods/dream-sight/`、`mods/star-chart/`）。
- 新增 Mod 后，同步更新根目录 `README.md` 表格及 `scripts/deploy-local.ps1` 的目录映射 `$FolderMap`（部署目录统一采用 `ShapeOfDreams<PascalCase>`）。
- 根目录 `scripts/build-all.ps1` 会自动扫描所有 `mods/*/build.ps1`，并在 Mod 目录存在 `scripts/check-localization.ps1` 时自动执行多语言校验。

## 2. 每个 Mod 的必需文件

- `build.ps1`（CRLF）：调用 .NET Framework `csc.exe` 编译到 `bin\Release\<ModAssembly>.dll`。若支持自定义游戏路径，需暴露 `[string]$OutDir` 与 `[string]$GameDir` 参数。
- `about/metadata.json`：Mod 元信息（`id`、`name`、`author`、`modVer`、`supportedGameVer`、`assemblies`）。注意字段名严格使用 `modVer`（非 `version`）与 `assemblies`（非 `entryDll`），且 `modVer`（规范化为 4 段）必须与 `Properties/AssemblyInfo.cs` 的 `AssemblyFileVersion` 完全一致，否则 `scripts/deploy-local.ps1` 将中止部署。
- `about/description.txt` & `about/changelog.txt`：双语说明与更新日志；`about/description.txt` 严格 `< 8,000` 字节（满足 Steam Workshop 字符上限）。
- `README.md`：中英双语功能说明、快捷键/配置项与构建/测试方法。
- `*.csproj` / `*.sln`：便于 IDE 阅读与导航（`TargetFramework=netstandard2.1`、`LangVersion=5`、`NoStdLib=true`、`DisableImplicitFrameworkReferences=true`、`GenerateAssemblyInfo=false`），引用需与 `build.ps1` 保持一致（`<Private>False</Private>`）。
- `tests/`：分离纯 C#（零 Unity/Dew/Harmony 引用）`Core/` 单元测试与 `tests/run-tests.ps1`（含 `Mono.CecilX` 产物契约审计）。

## 3. 语言、编译器与引擎契约

- 当前构建脚本直接调用 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，源码必须兼容 **C# 5.0**（不使用 `$""` 字符串插值、`?.` 空条件、表达式体成员、`out var`、`nameof`、`using static`、元组、`??=`、目标类型 `new()` 等 C# 6+ 语法）。
- 源文件路径或注释包含非 ASCII 字符时，保持 UTF-8 编码与 `/codepage:65001`；遵循 `.gitattributes` 行尾约定（`*.cs`/`*.md`/`*.json`/`*.csproj`/`*.sln` 为 **LF**，`*.ps1` 为 **CRLF**）。
- `Dew.Core`、`Dew.Contents`、`Dew.UI` 中的游戏类型全部位于全局命名空间（Global），**严禁**写 `using Dew;`。
- 严禁调用 `harmony.PatchAll()`：必须按能力分组使用 `harmony.CreateClassProcessor(type).Patch()`，并在 `OnDestroy()` 中完整 `UnpatchAll(harmony.Id)` 清理。
- 所有 Mod 均采用零 AssetBundle 原生 UI（严禁引用 `UnityEngine.AssetBundleModule`）：程序化 SDF 贴图需标记 `HideFlags.DontSave` 并在 `OnDestroy()` 销毁；严禁克隆原生 `View` 组件；`Esc` 关闭需统一注册 `GlobalUIManager.AddBackHandler`。

## 4. 本地化目录约定

- 外置或内嵌的多语言资源统一放在 `mods/<mod-name>/localization/`（新 Mod 优先采用全 13 种官方语言内嵌 `catalog.json` + `scripts/check-localization.ps1` 校验零缺失、零空译文、零占位符错配、零孤儿键；语种列表：`en-US`、`zh-CN`、`zh-TW`、`ja-JP`、`ko-KR`、`ru-RU`、`de-DE`、`fr-FR`、`es-MX`、`it-IT`、`pt-BR`、`pl-PL`、`tr-TR`），避免在业务逻辑中散落硬编码文案。

## 5. Git 忽略规则

以下内容严禁提交进 Git：

- 编译与 IDE 产物：`bin/`、`obj/`、`*.dll`、`*.pdb`、`.vs/`、`*.user`、`*.suo`。
- 临时、测试与发布暂存目录：`build-temp/`、`qa/`、`qa-*/`、`workshop/`、`release/`、`ui-project/`。
- 日志与临时文件：`*.log`、`*.tmp`、`*.bak`。

所有 Mod 均采用零 AssetBundle 原生 UI，不提交 `assets/` 目录。

## 6. 统一零 `[MOD]` 默认与 `isAlteringGameplay` 策略

为保证整套 Mod 在 v1.4.1+ 跨平台联机与成就环境下开箱即用，所有套件 Mod 必须遵守以下策略：

- **出厂默认 `isAlteringGameplay = false`**：全新安装启用任意套件 Mod 时，不附加 `[MOD]` 大厅标签、不阻断跨平台联机、不篡改角色数值或原生 `DewProfile` 跨平台存档结构。
- **严格纯客户端 Mod（如 `DreamSight`、`StarChart`）**：始终保持 `instance.isAlteringGameplay = false`，并在 `Mono.CecilX` 审计中校验零服务端状态改写。
- **混合型 Mod（如 `DreamMeter`、`Dreamtrace`、`DreamPact`）**：默认关闭会改写玩法或房主状态的选项（此时 `isAlteringGameplay = false`）；仅当用户显式开启改写类功能时，才同步将 `instance.isAlteringGameplay` 切换为 `true`，并在跨平台大厅活跃时通过 `DewMod.IsHostingCrossPlayLobby()` 护栏阻止改写 Hook 生效且提示重建大厅。**严禁**伪造或绕过 `DewMod.isGameplayAltered`。

## 7. 快捷键、菜单按钮与控制台命令防冲突登记表

新增 Mod 必须先在本表登记未占用的默认热键、菜单按钮对象名与 `sod_*` 命令前缀；所有热键均须在设置页支持改键，并在输入焦点处于 `TMP_InputField`/`InputField` 时自动屏蔽。

| Mod 目录 | Mod ID | 主/辅助默认热键 | 菜单按钮名称 | 控制台命令 |
| --- | --- | --- | --- | --- |
| `mods/dream-sight` | `com.yemengqi.shapeofdreams.dreamsight` | `F3`、`Shift+F3` | `DreamSight_MenuButton` | `sod_sight`, `sod_sight_preset`, `sod_sight_perf`, `sod_sight_save` |
| `mods/star-chart` | `com.yemengqi.shapeofdreams.starchart` | `F4`、`Shift+F4` | `StarChart_MenuButton` | `sod_starchart`, `sod_starchart_overlay`, `sod_starchart_export`, `sod_starchart_card`, `sod_starchart_import`, `sod_starchart_presets`, `sod_starchart_undo`, `sod_starchart_save` |
| `mods/save-manager` | `com.yemengqi.shapeofdreams.savemanager` | `F9`、`F5`、`F8`、`R`/`N`/`Esc`（团灭层） | `Dreamtrace_SaveManagerButton` | `sod_save`, `sod_save_named`, `sod_load_latest`, `sod_saves`, `sod_autosave`, `sod_export_latest` |
| `mods/skill-control` | `com.yemengqi.shapeofdreams.skillcontrol` | `F7`、`F6`（3 秒双击）、`LAlt`（游戏详情键） | `ShapeOfDreams_CombatInsightButton` | `sod_skill_control`, `sod_skill_stats_reset`, `sod_skill_control_save` |
| `mods/dream-pact` | `com.yemengqi.shapeofdreams.dreampact` | `F10`、`LAlt+RightClick`、`LShift+Drag`、`Delete` | `DreamPact_MenuButton` | `sod_pact`, `sod_pact_status`, `sod_pact_audit`, `sod_pact_save` |

- **游戏 / 系统 / Steam 保留键（不得设为默认值）**：`Esc`、`Tab`、`M`、`Q`/`W`/`E`/`R`/`D`/`Space`/`WASD`、`F11`（系统全屏）、`F12`（Steam 截图）。
- **剩余可用功能键（供未来新 Mod 申请）**：`F1`、`F2`（需确认不与调试/录屏软件冲突）或 `Shift`/`Ctrl` 组合键。
