# Mod Repository Conventions

本仓库统一管理《梦之形》（Shape of Dreams）多个 Mod。新增或重构 Mod 时请遵循以下约定。

## 1. 目录命名

- 所有 Mod 统一放在 `mods/<kebab-case-mod-name>/` 下（例如 `mods/skill-control/`、`mods/save-manager/`）。
- 新增 Mod 后，同步更新根目录 `README.md` 表格及 `scripts/deploy-local.ps1` 的目录映射 `$FolderMap`。

## 2. 每个 Mod 的必需文件

- `build.ps1`：调用 .NET Framework `csc.exe` 编译到 `bin\Release\<ModAssembly>.dll`。若支持自定义游戏路径，建议暴露 `[string]$GameDir` 参数。
- `about/metadata.json`：Mod 元信息（`id`、`name`、`author`、`modVer`、`supportedGameVer`、`assemblies`）。
- `README.md`：功能说明、快捷键/配置项与构建方法。
- `*.csproj` / `*.sln`：便于 IDE 阅读与导航，引用需与 `build.ps1` 保持一致（`<Private>False</Private>`）。

## 3. 语言与编译器兼容

- 当前构建脚本直接调用 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，源码必须兼容 **C# 5.0**（不使用 `$""` 字符串插值、`?.` 空条件、表达式体成员、`out var`、元组等 C# 6+ 语法）。
- 源文件路径包含非 ASCII 字符或中文注释时，保持 UTF-8 编码与 `/codepage:65001`。

## 4. 本地化目录约定

- 外置或内嵌的多语言资源统一放在 `mods/<mod-name>/localization/`（如 `catalog.json` 或 `<lang>.json`），避免在业务逻辑中散落硬编码文案。

## 5. Git 忽略规则

以下内容严禁提交进 Git：

- 编译与 IDE 产物：`bin/`、`obj/`、`*.dll`、`*.pdb`、`.vs/`、`.vscode/`、`*.user`、`*.suo`。
- 临时、测试与发布暂存目录：`build-temp/`、`qa/`、`qa-*/`、`workshop/`、`release/`、`ui-project/`。
- 日志与临时文件：`*.log`、`*.tmp`、`*.bak`。

运行时确实依赖的最小资源包（例如 `mods/save-manager/assets/savemanager_ui`）需在 `.gitignore` 中保留并在 `.gitattributes` 中标记为 `binary`。
