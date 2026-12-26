# 梦境契约 · 联机护航与公平审计 / DreamPact — Co-op Guard & Fair-Play

`com.yemengqi.shapeofdreams.dreampact` · `v1.0.0` · **13 Official Languages** · **Zero AssetBundles** · **Dynamic Cross-Play Safe**

---

## 快速上手 / Quick Start

- **打开主面板 / Open Hub**: 按 **`F10`** 或在标题/暂停菜单点击 **「梦境契约 / DreamPact」**。
- **模式切换 / Mode Switch（全系列统一零 `[MOD]` 默认架构）**:
  - **跨平台纯客机模式 / Cross-Play Pure Client Mode**（**默认开箱即用**，`isAlteringGameplay = false`）：无 `[MOD]` 房间标记，支持创建与加入 v1.4.1+ 跨平台联机房间；开箱启用**客机只读公平核验面板（揭露伪装改房/隐藏槽位）**、**左上角小队状态与公平徽章 HUD**、**个人装备锁**、**LShift+拖拽联动交换**、**非阻塞离房提醒**与**大厅耗时修正**。
  - **房主联机护航模式 / Host Co-op Guardian**（按需一键开启或勾选任意房主开关，`isAlteringGameplay = true`）：诚实启用玩法修改标记并解锁**防抢保护（兼容原版私密掉落）**、**乔纳斯防误伤**、**裂隙软拦截与首领准备确认**、**背包内快速拆解**、**房主反作弊拦截/自动移出**与 **2P/3P 人数上限**（100% 兼容无 Mod 原版队友）。
- **快捷键 / Hotkeys**:
  - `F10`: 打开/关闭主面板
  - `LAlt + Right-Click`（编辑模式）: 锁定 / 解锁记忆或精粹
  - `LShift + Drag`（编辑模式）: 联动交换记忆与全部挂载精粹（安全处理腐化混沌 4↔3 槽差）
  - `Delete`（编辑模式长按 0.35s）: 背包内安全快速拆解（仅单人 / 房主 / 模组房主，原版房客机安全禁用）
- **控制台指令 / Console Commands**:
  - `sod_pact` · `sod_pact_status` · `sod_pact_audit` · `sod_pact_save`

---

## 模块架构 / Architecture

| Layer | Purpose |
|---|---|
| `Core/` | 15 份零 Unity/Dew 依赖的纯 C# 5.0 引擎（可脱离游戏直接单元测试）：星座/槽位/6处理器面板核验、因果事务账本、3级证据分级策略、防抢状态机、装备锁持久化、4↔3 序列化交换队列、乔纳斯与裂隙状态机、13语言聊天投票、大厅时长算法与协议编解码。 |
| `AntiCheat/` | 20 条多层规则（T1 确定性不变量 / T2 因果账本与公式残差 / T3 启发式参考），显式豁免高轮回、腐化混沌第4槽、噩梦之口+3、维斯珀/尤巴尔/鲸鱼转化、超暴击与房主自身玩法 Mod。 |
| `Protection/` | 兼容 v1.4 `DewPlayer.shareItemsWhenDropped` 的房主防抢、`ControlManager.dropConstraint` 协作链式装备锁、P2P 防乱序 `LShift+Drag` 交换、以及安全边界明确的快速拆解。 |
| `Escort/` | 乔纳斯防误伤（4模式）、裂隙就绪扫描（含无 Mod 客机逛店启发式）、零客机 Mod 聊天 `1/0` 首领准备确认、2P/3P/4P 房间人数上限与续档耗时修复。 |
| `Patches/` | 6 组能力隔离的 `PatchHost`（严格禁止 `PatchAll()`，卸载时精准 `UnpatchAll(id)`）。 |
| `UI/` | 100% 程序化 SDF 纹理与原版 TMP 字体，支持全部 13 种官方语言与 `Esc` 返回栈。 |

---

## 本地构建与测试 / Local Build & Tests

```powershell
# 1. Build Release DLL
.\mods\dream-pact\build.ps1

# 2. Validate 13-language localization catalog
.\mods\dream-pact\scripts\check-localization.ps1 -StrictOrphans

# 3. Run full build + headless Core unit tests + Mono.CecilX contract audit
.\mods\dream-pact\tests\run-tests.ps1
```
