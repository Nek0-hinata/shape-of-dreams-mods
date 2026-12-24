# Shape of Dreams Mods

《梦之形》（Shape of Dreams）个人 Mod 多项目统一仓库（Monorepo）。

## 收录 Mod

| 目录 | 名称 | 当前版本 | 简介 |
| --- | --- | --- | --- |
| [`mods/skill-control`](mods/skill-control/) | 梦境战策 · DPS伤害统计与升级军师 / DreamMeter — DPS, Build & AutoCast | `v2.0.0` | 零 AssetBundle 原生战斗分析工作台：全 105 种精粹理论最优预测引擎、精确双层背包梦尘规划、全局最优换槽（单/双/多槽轮换）、混沌祭坛三选一与全局精粹实时预测、重复精粹合并 vs 拆解决策、3 档渐进式体验预设与 10 项提示自由开关、实时 HUD 穿透/脱战淡化/普攻追踪、承伤减免与 5 秒死因回放、智能移动预判与净化让位自动施法、联机分片同步 v8 与 13 国官方语言 |
| [`mods/save-manager`](mods/save-manager/) | 梦痕档案 · 存档管理器 / Dreamtrace — Save Manager | `v2.1.0` | 零 AssetBundle 原生 UI、团灭自动回滚与大灾变式 10 秒投票重来（支持未装 Mod 队友聊天投票、内置 CC0 音效与本地自定义音频替换）、压缩归档（`.dtz`）、原生 `RestartSession` 会话恢复（免客机装 Mod） |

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
    └── save-manager/
```

## 快速构建与部署

使用 Windows PowerShell（默认从 `C:\Program Files (x86)\Steam\steamapps\common\Shape of Dreams` 读取托管 DLL）：

```powershell
# 构建全部 Mod
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-all.ps1

# 仅构建单个 Mod
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-all.ps1 -Mod skill-control

# 构建并部署到游戏 Mods/ 目录
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-local.ps1 -Mod skill-control

# 跳过构建直接部署已有 Release 产物
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-local.ps1 -SkipBuild
```

新增或维护 Mod 的目录与代码规范见 [`docs/mod-conventions.md`](docs/mod-conventions.md)。
