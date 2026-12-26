# 星轨档案 · StarChart

**纯客户端（`isAlteringGameplay = false`）· 跨平台联机安全 · 跨平台存档安全 · 零 AssetBundle · 13 国官方语言**

`StarChart` 是面向 *Shape of Dreams* v1.4.2+ 的大厅配装预设库、可复制构筑代码协议（`SC1-L` / `SC1-R`）、局内队伍星座查看器、星之路与隐藏前置追踪器以及无损生涯归档中心。

---

## 快速上手 / Quick Start

| 操作 / Action | 快捷键 / 入口 |
|---|---|
| 打开 / 关闭星轨档案主界面 (`StarChart Hub`) | **`F4`**（可在设置中自由改键），或标题界面 / ESC 菜单 `星轨档案` 按钮、大厅右上角快捷入口、局内角色详情页旁按钮 |
| 开关非阻塞局内构筑清单 & 解锁追踪面板 | **`Shift + F4`** |
| 结算界面一键复制单局码 / 图文卡 | 结算画面右下角 `复制构筑码` / `复制图文卡` |
| 控制台命令 | `sod_starchart`, `sod_starchart_overlay`, `sod_starchart_export`, `sod_starchart_card`, `sod_starchart_import [code]`, `sod_starchart_presets`, `sod_starchart_undo`, `sod_starchart_save` |

### 主要功能 / Core Features
1. **无限配装预设（Cross-Save 安全）**：完整打包旅行者、初始记忆、4 类星座、既视感（支持一键清空）、湮灭禁用、清醒梦与可选外观；支持原版 A–E 槽位本地别名与一键撤销。所有扩展数据独立保存在 `Application.persistentDataPath/ShapeOfDreamsStarChart/`（原子 `.tmp` + `.bak` 写入），从不修改原版 5 槽位数据结构。
2. **构筑代码协议（`SC1-L` / `SC1-R`）与 13 语言图文卡**：
   - `SC1-L-<Base64Url>-<CRC32Hex8>`：大厅配装预设（可选附带局内目标构筑清单）。
   - `SC1-R-<Base64Url>-<CRC32Hex8>`：局内/结算/历史单局完整快照（记忆等级、精粹品质、星座、清醒梦、迷失域深度与结局）。
   - 支持直接粘贴包含攻略/聊天文字的整段消息自动正则提取；导入前提供逐项智能差异预览与安全部分应用（自动按本地星级生效、跳过未解锁/槽位溢出/房主专属项）。
3. **局内队伍星座查看与追踪**：查看自己与所有队友星座（标注跨色槽 `0.5×` 衰减并兼容续档），追踪 9 位旅行者星之路与熟练度、成就、幻想、图鉴发现弹窗及隐藏 Boss 前置（海兽 8 雪堆、北极星 5 破雕像 + 500% 罗盘、厄瑞玻斯 4 渡鸦、遗忘者倒计时、饕餮呼唤）。
4. **无损生涯归档**：自动后台 JSONL 归档每局记录（突破原版 20 局上限），懒加载聚合统计，对选人与战斗零帧率影响。

---

## 本地构建与测试 / Build & Test

```powershell
# 编译 DLL（输出 mods/star-chart/bin/Release/ShapeOfDreamsStarChart.dll）
powershell -ExecutionPolicy Bypass -File mods\star-chart\build.ps1

# 运行 13 国本地化校验 + 编译 + 纯 C# 核心单元测试 + Mono.CecilX 合约审计
powershell -ExecutionPolicy Bypass -File mods\star-chart\tests\run-tests.ps1
```
