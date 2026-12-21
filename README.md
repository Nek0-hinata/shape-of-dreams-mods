# Shape of Dreams Mods

《梦之形》（Shape of Dreams）个人 Mod 多项目统一仓库（Monorepo）。

## 收录 Mod

| 目录 | 名称 | 当前版本 | 简介 |
| --- | --- | --- | --- |
| [`mods/skill-control`](mods/skill-control/) | Skill Control & Combat Insight | `v0.6.0` | 零 AssetBundle 程序化战斗数据收集、反事实/Shapley 归因、升级收益顾问、自动施法目标控制 |
| [`mods/save-manager`](mods/save-manager/) | Dreamtrace — Save Manager / 梦痕档案 | `v1.4.4` | 多槽位存档快照与会话热读档管理 |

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
