# Skill Control & Combat Insight（战斗洞察与技能控制）

打《梦之形》时，看清**伤害到底从哪来**、**梦尘先花在哪最赚**、**地上掉的精粹塞哪格最好**，顺便把老乱丢的**自动施法**管顺手。

> 支持游戏全部 **13 种官方语言** · 单人/联机均可用 · 纯原生界面零卡顿 · 当前版本 **`v1.0.0`**

![梦境战斗剖析工作台实机截图](about/screenshots/workbench-causality.png)

---

## 打完一波怪，终于知道伤害都是哪来的

开打后右上角会常驻一个不挡视野的小面板：每个技能的直伤、连锁、精粹触发占比用不同颜色标清，带暴击率和最近 30 秒的输出波动曲线。你可以随便拖动它，也可以在 **标准 / 极简 / 支援** 三种模式和 **整局 / 地图 / 房间** 范围间切换。

![战斗中右上角常驻 HUD 实机截图](about/screenshots/hud-combat.png)

按 **`F7`** 打开完整工作台，左侧点选任意记忆，右侧就能看到：
- 这个技能的伤害到底靠攻击力还是法术强度缩放；
- 每个装上去的精粹到底帮了多少忙，还是其实在拖后腿（比如减伤类精粹会直接亮红灯标出损失）；
- 顶部的**诊断雷达栏**会自动帮你总结当前构筑的主缩放轴和最大负向乘区。

---

## 梦尘有限，先升哪个最赚？

逛强化祭坛时，把鼠标移到任意记忆或精粹上，弹窗里会直接多出一段实测收益预测：

- **整套 DPS 提升 %** 和 **本槽提升 %**
- **每 100 梦尘性价比**（帮你把钱花在刀刃上）
- **全身升级排名**（比如 `#2/11`，排第一会标出金色 `★ 全身 #1/N`）
- 按住游戏自带的「显示详情」键（默认 `LAlt`）还能展开更细的拆解说明。

![强化祭坛记忆升级收益弹窗实机截图](about/screenshots/tooltip-shrine-upgrade.png)

在 **`F7` → 升级顾问** 里，所有可升级的记忆和精粹会按实测提升排成一排，一键就能切换按 **「整套 DPS」** 或 **「梦尘性价比」** 排序。如果检测到某个精粹换到另一个槽位就能白嫖更多伤害，顶部还会自动弹出 **「★ 零成本换槽优化建议」**。

![升级顾问实机截图](about/screenshots/workbench-advisor.png)

> 小提示：升级某一个记忆或精粹时，**不会**把其他技能已经打出来的实战记录清零；还没实战样本的新技能会先标注「理论预估」，打完怪后自动切换到「实战校准」。

---

## 地上掉了个精粹，不知道塞哪个记忆上？

直接把鼠标移到地上或商店里的精粹上，弹窗会直接告诉你把它装在哪个记忆上最赚——列出 **`#1` 最佳槽位**、**`#2` 备选槽位** 以及预计的整套 DPS 提升。全局生效的精粹也会明确提醒「任意槽位均可」。

![地面精粹最佳镶嵌槽位推荐实机截图](about/screenshots/tooltip-ground-gem.png)

---

## 奶了多少、盾挡了多少、伤害怎么吃掉的？

切到 **`F7` → 生存与支援**，有效治疗、过量治疗（利用率）、护盾赋予与吸收、实际承伤以及护甲/免疫抵消一目了然。

![生存与支援面板实机截图](about/screenshots/workbench-support.png)

---

## 自动施法总往奇怪的地方丢？

如果你玩铋自动施法、偏执触发，或者带了群体净化，却老看到它把保命/奶/净化技能往敌人脸上丢——切到 **`F7` → 技能控制** 即可按需开关：

- 群体净化强制对自己释放
- 净化类技能优先自己，治疗/护盾类优先低血量队友
- 默认仅在房主/服务端生效，联机不抽风
- **绝不干涉你的手动施法**

![技能控制面板实机截图](about/screenshots/workbench-skillcontrol.png)

---

## 全 13 官方语言，零重启实时切换

默认自动跟随你在游戏里选的语言（`简体中文` / `繁體中文` / `English` / `日本語` / `한국어` / `Русский` / `Deutsch` / `Français` / `Español` / `Italiano` / `Português` / `Polski` / `Türkçe`）。也可以在 **`F7` → 设置** 里随时手动切换，界面和弹窗会立刻生效，无需重启游戏。

![英文界面实时切换实机截图](about/screenshots/workbench-multilang.png)

想微调某句翻译？在 `<persistentDataPath>/ShapeOfDreamsSkillControl/Localization/<语言代码>.json`（例如 `en-US.json`）放入键值对 JSON，再点设置页的 **「重载」** 按钮即可热加载。

---

## 快捷键与快速上手

1. **进图打一两波怪**：右上角 HUD 自动开始统计并校准你的输出数据。
2. **逛祭坛 / 看地上精粹**：直接悬停即可看到提升排名、梦尘性价比和最佳槽位推荐。
3. **打开工作台细看**：
   - **`F7`**：打开 / 关闭梦境战斗剖析工作台（可在设置页自定义按键）
   - **`F6`**：清零整局 / 地图 / 房间统计（可在设置页自定义按键，输入框打字时不会误触）
   - **`Esc` 暂停菜单**：点击 **「战斗洞察」** 入口
   - **控制台命令**：`sod_skill_control`、`sod_skill_stats_reset`、`sod_skill_control_save`

**联机说明**：由房主端权威统计并自动压缩同步给所有客户端（含 Boss 伤害与 30 秒趋势曲线），单人游玩无额外同步开销。

---

## English Quick Start

**Skill Control & Combat Insight (`v1.0.0`)** helps you see where your damage really comes from, spend Dream Dust on the best upgrades, slot dropped essences wisely, and keep supportive auto-casts from hitting the wrong target — with all **13 official Shape of Dreams languages** built in.

- **Pinned HUD**: Direct / chain / proc damage breakdown, crit rate, and a 30s DPS curve. Draggable, with Standard / Minimal / Support modes.
- **`F7` Workbench**: Causality breakdown, build diagnostic bar (primary scaling stat & negative modifier drag), **Upgrade Advisor** (Build DPS or `%/100 dust` ROI + free slot swap suggestions), **Support** (healing, overheal, shields, mitigation), **Skill Control** (Bismuth / Paranoia / Mass Cleanse targeting; manual casts untouched), and **Settings** (live language switcher & hotkey capture).
- **Tooltips**: Upgrade shrines show calibrated Build DPS %, slot %, Dream Dust ROI, and overall rank (`#1/N`). Unequipped ground/shop essences show your `#1` and `#2` best memory sockets. Hold the game's **Show Details** key to expand the full breakdown.
- **Keys**: `F7` toggle workbench · `F6` reset counters · `Esc` pause menu shortcut.

---

## 开发者本地校验与构建

```powershell
# 校验全部 283 条多语言词条（13 语种零缺失、零占位符错配）
powershell -NoProfile -ExecutionPolicy Bypass -File .\mods\skill-control\scripts\check-localization.ps1

# 构建整个仓库全部 Mod
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-all.ps1

# 构建并部署 skill-control 到本地游戏 Mods/ 目录
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-local.ps1 -Mod skill-control
```
