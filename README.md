# Shape of Dreams Mods

《梦之形》（Shape of Dreams）个人 Mod 五合一套件统一仓库（Monorepo）——零 AssetBundle 原生 UI、严格 C# 5.0、默认全员零 `[MOD]` 跨平台友好、零快捷键与命令冲突。

## 收录 Mod

| 目录 | 名称 | 当前版本 | 默认模式 (`isAlteringGameplay`) | 简介 |
| --- | --- | --- | --- | --- |
| [`mods/skill-control`](mods/skill-control/) | 梦境战策 · DPS伤害统计与升级军师 / DreamMeter — DPS, Build & AutoCast | `v2.0.0` | 默认 `false`（开启自动施法时动态切换为 `true`） | 零 AssetBundle 原生战斗分析工作台：全 105 种精粹理论最优预测引擎、精确双层背包梦尘规划、全局最优换槽（单/双/多槽轮换）、混沌祭坛三选一与全局精粹实时预测、重复精粹合并 vs 拆解决策、3 档渐进式体验预设与 10 项提示自由开关、实时 HUD 穿透/脱战淡化/普攻追踪、承伤减免与 5 秒死因回放、智能移动预判与净化让位自动施法、联机分片同步 v8 与 13 国官方语言 |
| [`mods/save-manager`](mods/save-manager/) | 梦痕档案 · 存档管理器 / Dreamtrace — Save Manager | `v2.1.0` | 默认 `false`（被动归档模式；开启主动恢复/团灭重来时切换为 `true`） | 零 AssetBundle 原生 UI、团灭自动回滚与大灾变式 10 秒投票重来（支持未装 Mod 队友聊天投票、内置 CC0 音效与本地自定义音频替换）、压缩归档（`.dtz`）、原生 `RestartSession` 会话恢复（免客机装 Mod） |
| [`mods/dream-pact`](mods/dream-pact/) | 梦境契约 · 联机护航与公平审计 / DreamPact — Co-op Guard & Fair-Play | `v1.0.0` | 默认 `false`（跨平台纯客户端审计与锁装；一键切换房主联机护航时为 `true`） | 联机护航与多维度零误报反作弊审计套件：20 条 3 级证据公平性审计规则（兼容无尽高循环、腐化混沌 4 槽、贪婪之口 +3、铋自动施法与房主自有 Mod）、小队状态 HUD 与 4 页取证面板、个人装备防误丢/防误拆锁、`LShift+拖拽` 原子换槽（支持 4↔3 槽）、房主掉落防抢与 `shareItemsWhenDropped` 联动、乔纳斯防误杀保护、传送门/Boss 准备检查与 13 国官方语言 |
| [`mods/dream-sight`](mods/dream-sight/) | 梦境明眸 · 战场清晰度、危机预警与帧率优化 / DreamSight — Combat Clarity, Crisis HUD & FPS | `v1.0.0` | 永久 `false`（严格纯客户端，跨平台安全） | 纯客户端战场清晰度、危机预警与合法帧率优化：5 通道（保护/自身/队友/敌人/经验球）双层混合 VFX 透明度与友方 AoE 区分、三层零紫粉材质安全仓、高对比程序化战斗准星环、致死诅咒/减疗/锁技实时危机 HUD 与双源一击保护（OSP）指示器、屏外 Boss 免疫柱指针、44.1kHz 程序化语音/音效教练（支持自定义音频替换）、自适应粒子/灯光/伤害数字聚合与纯客户端残余特效清理、13 国官方语言 |
| [`mods/star-chart`](mods/star-chart/) | 星轨档案 · 配装预设、构筑代码与图鉴生涯 / StarChart — Presets, Build Codes & Career Hub | `v1.0.0` | 永久 `false`（严格纯客户端，跨平台安全） | 跨平台存档安全的全量配装与构筑传播中心：无限命名预设与 A–E 槽别名（英雄/记忆/星座/既视感一键清空/抹除禁选/清醒梦/外观，支持一键撤销）、超紧凑可复制构筑代码（`SC1-L` 厅内预设 / `SC1-R` 局内与结算快照，CRC32 校验与聊天正文自动提取）、导入前差异预览与新手部分应用降级、13 国语言纯文本/Markdown/BBCode 构筑卡片导出、局内队友星座与隐藏成就/星途进度追踪、懒加载无损生涯战绩归档 |

## 统一零 `[MOD]` 默认与跨平台联机套件架构

本仓库 5 款 Mod 遵循统一的 **Zero-`[MOD]` Default & Cross-Play Suite** 协同设计，可同时安装且零冲突：

- **默认全员零 `[MOD]` 标记（v1.4.1+ 跨平台联机安全）**：
  - **严格纯客户端（永久 `isAlteringGameplay = false`）**：`DreamSight`、`StarChart` 永不修改游戏逻辑、数值或原生存档结构，全程兼容主机/PC 跨平台建房与加入。
  - **动态按需切换（出厂默认 `isAlteringGameplay = false`）**：`DreamMeter`（默认关闭自动施法，仅运行只读统计与升级预测）、`Dreamtrace`（默认被动归档只读保护，开启主动恢复或团灭重来时切换为 `true`）、`DreamPact`（默认跨平台纯客户端审计/锁装/换槽模式，一键切换房主联机护航或开启房主改写项时切换为 `true`）。当房主处于跨平台大厅中时，各 Mod 均内置 `IsHostingCrossPlayLobby` 护栏，阻止任何改写类 Hook 触发并提示重建大厅。
- **零冲突协同契约**：
  - **零 Harmony `PatchAll()`**：全部采用能力隔离式 `CreateClassProcessor(type).Patch()` + `OnDestroy()` 完整卸载。
  - **零 AssetBundle 原生 UI**：全部复用游戏原生 SDF 字体/图标与程序化 9-slice 贴图，独立命名暂停/标题菜单按钮并统一接入 `GlobalUIManager.AddBackHandler` Esc 返回栈，不克隆原生 `View`。
  - **零热键与命令碰撞**：全部支持设置页改键与输入框打字防误触。

### 快捷键与控制台命令速查表

| Mod | 主窗口热键 | 辅助热键 | 控制台命令前缀 |
| --- | --- | --- | --- |
| `dream-sight` (DreamSight) | `F3` | `Shift+F3`（切换清晰度/帧率预设） | `sod_sight`, `sod_sight_preset`, `sod_sight_perf`, `sod_sight_save` |
| `star-chart` (StarChart) | `F4` | `Shift+F4`（局内构筑清单与解锁追踪浮窗） | `sod_starchart`, `sod_starchart_overlay`, `sod_starchart_export`, `sod_starchart_card`, `sod_starchart_import`, `sod_starchart_presets`, `sod_starchart_undo`, `sod_starchart_save` |
| `save-manager` (Dreamtrace) | `F9` | `F5`（快速存档）、`F8`（标题页设为继续）、`R`/`N`/`Esc`（团灭倒计时） | `sod_save`, `sod_save_named`, `sod_load_latest`, `sod_saves`, `sod_autosave`, `sod_export_latest` |
| `skill-control` (DreamMeter) | `F7` | `F6`（3 秒双击清零统计）、`LAlt`（展开详情拆解） | `sod_skill_control`, `sod_skill_stats_reset`, `sod_skill_control_save` |
| `dream-pact` (DreamPact) | `F10` | `LAlt+右键`（锁定/解锁装备）、`LShift+拖拽`（记忆+精粹原子换槽）、`Delete`（背包快捷拆解） | `sod_pact`, `sod_pact_status`, `sod_pact_audit`, `sod_pact_save` |

*(已主动避开游戏/系统/Steam 保留键：`Esc`、`Tab`、`M`、`F11`、`F12`。)*

## 仓库结构

```text
.
├── .gitignore
├── .gitattributes
├── README.md
├── docs/
│   └── mod-conventions.md
├── scripts/
│   ├── build-all.ps1
│   └── deploy-local.ps1
└── mods/
    ├── skill-control/
    ├── save-manager/
    ├── dream-pact/
    ├── dream-sight/
    └── star-chart/
```

## 快速构建与部署

使用 Windows PowerShell（默认从 `C:\Program Files (x86)\Steam\steamapps\common\Shape of Dreams` 读取托管 DLL）：

```powershell
# 构建全部 5 个 Mod（自动执行所有包含 scripts\check-localization.ps1 的多语言校验）
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-all.ps1

# 仅构建单个 Mod（可选: skill-control | save-manager | dream-pact | dream-sight | star-chart）
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-all.ps1 -Mod dream-pact

# 构建并部署全部或单个 Mod 到游戏 Mods/ 目录（自动校验 metadata.json 与 DLL 版本一致）
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-local.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-local.ps1 -Mod dream-sight

# 跳过构建直接部署已有 Release 产物
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-local.ps1 -SkipBuild
```

新增或维护 Mod 的目录、跨平台默认策略与热键防冲突规范见 [`docs/mod-conventions.md`](docs/mod-conventions.md)。
