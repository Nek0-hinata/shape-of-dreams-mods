战斗洞察与技能控制 / Combat Insight & Skill Control
看清伤害来源，比较升级收益，查看精粹效果与已支持的配装联动。中英界面跟随游戏语言。

0.4.14 更新：工坊界面修复与游戏 1.4 支持

- 修复一种会导致启用后 F7 无面板、ESC 无“战斗洞察”入口的工坊加载问题；界面加载失败后可以自动重试，也可按 F7 立即重试。
- 新增烹饪、解放、超对称、操控、炼制、刺猬、轻盈、滑动 8 种精粹的独立效果预览。当前覆盖导出目录中的 94/103 个条目、260 个公式。
- 更新轻盈/滑动配装计算、粉碎与元素转换/施放来源联动，以及超对称主机/客户端的护盾容量读取。
- 加入当前配装的动态实测，补齐换装、品质和等级变化后的记录清理，改善新版伤害、治疗与护盾接口兼容。


使用方法

- 订阅并等待 Steam 下载完成，在游戏的模组管理中启用本模组。更新后重启游戏，让新版生效。
- 按 F7 打开/关闭完整面板，或从 ESC 菜单选择“战斗洞察”。右侧 HUD 可切换整局、地图、房间及玩家视图。
- 鼠标指向记忆或精粹图标查看效果和联动；按住游戏的“显示详情”键查看计算范围。未装备精粹展示自身效果，装备后可显示支持的槽位联动。
- 在升级井指向购买选项，比较当前值、升级值和收益。设置中可分别开关升级与配装预览，并调整字体、面板位置、大小和透明度。
- F6 重置本模组的战斗统计。控制台命令：sod_skill_control 开关面板；sod_skill_stats_reset 重置统计。


主要能力

- 伤害账本：按玩家、记忆与追加伤害来源拆分，区分生命/护盾伤害、过量伤害、护甲/免疫抵消，并展示可识别的公式采样和增益贡献。
- 升级与精粹预览：伤害、增幅、治疗、护盾、转化、冷却、充能、防御和移动；支持的连锁分别展示伤害、护盾、理论/有效治疗和冰核储量。
- 动态实测：房主本地记录当前配装的实际伤害、有效/过量治疗与护盾。它是战斗观察，不能当作独立精粹贡献或下一次升级预测。
- 友军自动施法目标：支持的净化和友军增益可优先自身或低血量队友；手动施法不受影响。
- 统计按对局 ID 保存在本模组自己的文件中，继续同一局可恢复。联机账本由房主结算同步，建议各端使用相同版本。


计算范围与验证
94/103 个条目是独立效果覆盖，不代表任意配装都已完整模拟。
单目标、双目标和条件行是不同情景，不能相加，也不是完整施放总伤或持续 DPS。有效回血受缺失生命限制；冰核储量是待发射伤害；护盾预测的基础值不含未支持的角色增幅。未支持项会注明，缺失数据时不会用零值冒充结果。账本的时段均秒伤包含停顿和非战斗时间。

完整冷却时间线、空间选敌、部分角色天赋、燃烧持续伤害及冰核后续发射等仍有范围限制。当前兼容验证针对游戏 r.1.4.0.13_s：33 项界面检查、423 项技能/伤害/精粹回归检查通过，21 类游戏挂钩可应用。尚未完成新版实机多人或所有配装的完整验收。

更新后仍打不开？
先确认 Steam 已完成下载，重启游戏并重新检查模组启用状态；避免同时启用同一模组的工坊副本和旧本地副本。若仍有问题，请留言附上游戏版本，以及游戏日志中包含 ShapeOfDreamsSkillControl 的报错，便于继续定位。


Combat Insight & Skill Control
Understand damage sources, compare upgrades, and inspect essence effects and supported loadout reactions. Chinese and English UI follows the game's language.

0.4.14: Workshop UI fix and game 1.4 support

- Fixed a reproduced Workshop loading issue that could leave F7 without a panel and ESC without Combat Insight. Failed UI loading can retry automatically or immediately through F7.
- Added individual previews for Culinary, Liberty, Supersymmetry, Control, Crucible, Hedgehog, Lightweight and Slippery. The current catalog covers 94 of 103 exported entries and 260 formulas.
- Updated Lightweight/Slippery loadout calculations, Shatter conversion and cast attribution, and host/client reads of Supersymmetry barrier capacity.
- Added live loadout observations, resets after equipment/quality/level changes, and improved compatibility with current damage, healing and shield interfaces.


Getting started

- Subscribe, wait for Steam to finish downloading, and enable the mod in the game's mod manager. Restart the game after updating.
- Press F7 to open/close the full panel, or choose Combat Insight in the ESC menu. Switch the HUD between run, map, room and player views.
- Hover memory or essence icons for effects and reactions. Hold the game's Show Details binding for calculation limits. Unequipped essences show individual effects; equipped ones can add supported slot interactions.
- Hover Upgrade Well purchases to compare current values, projections and gains. Settings include separate preview toggles, font size, panel position, size and opacity.
- F6 resets this mod's counters. Console commands: sod_skill_control toggles the panel; sod_skill_stats_reset resets statistics.


Features

- Combat ledger by player, memory and secondary source: health/shield damage, overkill, armor/immunity prevention, identifiable formula samples and modifier contributions.
- Upgrade and essence previews for damage, amplification, healing, barriers, conversions, cooldowns, charges, defense and movement. Supported reactions keep damage, barriers, theoretical/effective healing and Core storage separate.
- Live results on the local host: observed loadout damage, effective healing, overheal and shields. These are observations, not isolated essence contributions or predictions for the next upgrade.
- Friendly auto-cast targeting: supported cleanse and friendly buffs can prefer self or low-health allies. Manual casting is unchanged.
- Statistics persist in the mod's own files by run ID. Multiplayer ledgers use host-authoritative synchronization; keep versions consistent across players.


Scope and validation
94/103 entries means individual-effect coverage, not complete simulation of every build.
Single-target, two-target and conditional rows are alternatives, not additive totals, full-cast damage or sustained DPS. Effective healing is capped by missing health. Core storage is pending damage. Base barrier predictions exclude unsupported traveler modifiers. Unsupported effects are labeled; missing data never becomes a fictional zero. Scope-average DPS includes pauses and time outside combat.

Full cooldown timelines, spatial selection, some traveler passives, Burn DoT and subsequent Core emission remain limited. Validation targets game r.1.4.0.13_s: 33 UI checks and 423 skill/combat/essence checks passed; 21 native hook classes apply. Current-game live multiplayer and every loadout have not received complete acceptance testing.

Still unable to open the UI after updating?
Confirm Steam has finished downloading, restart the game and check that the mod is enabled. Avoid enabling both an old local copy and the Workshop copy. If it still fails, include your game version and log errors containing ShapeOfDreamsSkillControl in your comment.
