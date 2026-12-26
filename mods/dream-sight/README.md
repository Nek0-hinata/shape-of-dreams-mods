# 梦境明眸 · DreamSight

**《梦之形》（Shape of Dreams）纯客户端战场清晰度、实时危机预警与帧率优化 Mod**
*Pure Client-Side Combat Clarity, Self/Ally/Enemy VFX Distinction, Real-Time Crisis HUD & Procedural Audio Coach, and Legit FPS Optimizer for Shape of Dreams (v1.4.2+).*

- **Mod ID**: `com.yemengqi.shapeofdreams.dreamsight`
- **Assembly**: `ShapeOfDreamsDreamSight.dll`
- **Multiplayer Tier**: **Pure Client-Side (`isAlteringGameplay = false`)** — zero `[MOD]` lobby tag, 100% v1.4.1+ PC/Console Cross-Play safe, zero gameplay mutations, zero AssetBundles.
- **Languages**: 13 official game languages (`en-US`, `zh-CN`, `zh-TW`, `ja-JP`, `ko-KR`, `ru-RU`, `de-DE`, `fr-FR`, `es-MX`, `it-IT`, `pt-BR`, `pl-PL`, `tr-TR`).

---

## 功能总览 / Features

### 1. 五通道敌我特效分离管线 / 5-Channel VFX Clarity Engine
- **独立调节自身 & 队友特效**：精准控制自身与队友技能透明度、HDR 泛光抑制、镜头抖动与全屏闪光强度；**敌方危险预警永久免疫变暗**。
- **防紫块三层保护（Zero-Magenta Engine）**：延迟材质回收队列（`MaterialLifecycleVault`）+ `DewResources.onVariantsCleared` 活跃修复 + `DewEffect._poolRoot` 清理 + 同英雄联机 `_netPool` 隔离，以及 4 变体槽位满载时的 `MaterialPropertyBlock` 运行时回退。
- **敌我 AoE 区分 & 色盲色板**：友方地面预警圈自动转为冷青/碧绿色（自动豁免 `IOtherPlayersTonedDownDisable` 与 `Se_Curse_DarkUrge` 友军伤害），敌方红圈边框高对比增强，支持 4 套色盲友好调色板。
- **紫色经验球降噪**：缩小 `Pickup_BaseExpOrb` 视觉尺寸、降低透明度并转为柔和青/金色（不改动拾取范围）。
- **程序化高对比度准星**：4 种零 AssetBundle SDF 准星样式 + 外圈实时生存状态环（防秒杀/残血/妄想/硬控）。

### 2. 实时危机预警 HUD & 程序化音频教练 / Real-Time Crisis HUD & Audio Coach
- **高危减益与诅咒横幅**：实时监测 `Se_MirageSkin_Delusion_Delusional`（-90% 治疗）、`Se_MirageSkin_Oblivion_Silenced` / 北极星锁技、禁防秒杀诅咒（`Se_Curse_Fragility` / `Se_Curse_FragmentedBeing`）、`Se_Curse_DarkUrge` 友伤、各类高危诅咒、硬控、高叠层 DoT 及附近幻象精英。
- **防秒杀保护 (OSP) 就绪环**：主机直读 `Se_HeroOneShotProtection`，客机采用确定性状态机（≥80% 就绪 / 0.7s 免死窗 / 本房已消耗 / 下个裂隙充能 / 诅咒禁用提示），附带免死护符徽章。
- **屏外 Boss 免疫柱与庇护链箭头**：自动指向屏幕外的 Boss 免疫柱（`InfernusPillar`、`Azurak*Pillar`、`StarSeed`、`Polaris CursedDive_Stone`）与 `Se_MirageSkin_Sanctification` 无敌链源头。
- **程序化音频教练**：纯 C# 合成 6 种战术提示音，并支持在 `<persistentDataPath>/ShapeOfDreamsDreamSight/audio/` 放入自定义 `osp-triggered`、`osp-blocked`、`fatal-curse`、`hard-cc`、`low-hp`、`pillar-spawn`（`.ogg`/`.wav`/`.mp3`）热替换。

### 3. 合法纯客户端帧率优化 / Legit Pure-Client FPS Optimizer
- **自适应粒子与光源预算器**：基于非缩放帧时间 EMA 与迟滞防抖（`T0–T3`），帧率跌破目标时优先裁剪非敌方点光源、粒子上限、碎屑、拖尾与次级元素粒子，**永远不裁剪敌方预警**。
- **浮动伤害数字聚合器**：针对 `DewDamageNumberRenderer` 聚合高频微小伤害数字并执行活跃槽位软上限，始终保留暴击与自身承伤。
- **纯客户端残留特效清理**：安全缩短客户端 `EffectAutoDestroy` 卡死特效超时（原版 ~90s → 10–20s）并修剪闲置对象池，**绝不触碰服务端 `Actor` 生命周期**。
- **三套一键预设**：`Balanced (Clarity)` / `Co-op Chaos` / `Potato / Endless Loop FPS`。

---

## 快捷键与命令 / Hotkeys & Console Commands

| 快捷键 / 命令 | 说明 / Description |
| --- | --- |
| `F3` | 打开 / 关闭 DreamSight 设置面板 / Toggle DreamSight Workbench |
| `Shift+F3` | 一键暂停 / 恢复清晰度管线 / Quick Toggle Clarity Pipeline |
| `sod_sight` | 打开设置面板 / Toggle Dashboard |
| `sod_sight_preset` | 循环切换三套预设 / Cycle Preset |
| `sod_sight_perf` | 切换迷你 FPS 胶囊并输出诊断 / Toggle Mini FPS Pill & Log Diagnostics |
| `sod_sight_save` | 立即保存配置 / Save Config |

---

## 构建与测试 / Build & Test

```powershell
# 构建（Windows PowerShell，调用 .NET Framework csc.exe，严格 C# 5.0）
powershell -NoProfile -ExecutionPolicy Bypass -File .\mods\dream-sight\build.ps1

# 完整测试（13 国语言校验 + 构建 + Core 单元测试 + Mono.CecilX 纯客户端契约审计）
powershell -NoProfile -ExecutionPolicy Bypass -File .\mods\dream-sight\tests\run-tests.ps1
```
