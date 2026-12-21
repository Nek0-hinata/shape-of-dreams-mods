# Skill Control & Combat Insight (`v1.0.0`)

An independent **Shape of Dreams** mod featuring a zero-AssetBundle procedural combat analysis workbench, exact causal attribution, metadata-driven upgrade prediction, build diagnostics, 13-language localization, and host-authoritative friendly auto-cast target control.

## Highlights (`v1.0.0`)

### Telemetry & Exact Attribution
- **Compiled Expression getters** (`IdentityResolver`) with `FieldInfo` fallback for fast, low-overhead inspection of `ReactionChain`, `DamageData`, and `ActorFlags`.
- **Origin-tracked causal chains** (`DamageOriginPatch` on both `DamageData.SetAmountOrigin` overloads) with pooled trace frames, an 8-slot origin ring buffer, and a 16-slot per-Actor scaling ring cache.
- **Exact closed-form `AttributionMath`**: order-independent Shapley additive partition and closed-form counterfactual removal delta (eliminating flat × multiplier double-counting and handling zeroing steps on the pre-zero scale).
- **Dual-track & bilinear calibration** (`LoadoutEpochTracker`): separates displayed effective damage from overkill-free `PostArmor` calibration damage, uses bilinear weighted scaling sums (`Sum*W` / `Sum*WL`) to eliminate Jensen covariance bias, and tracks **granular per-slot structural fingerprints** so leveling one skill or upgrading one essence preserves calibration on untouched slots.
- **Encounter / Boss History & Build Diagnostic Radar**: archives up to 20 room/boss encounters (`EncounterRecord`, `SchemaVersion = 3` persistence) and highlights up to 4 real-time diagnostic pills (`Primary scaling`, `Damage drag`, etc.).

### Prediction & Build Advisor
- **Metadata-driven 105-gem prediction** (`GemCatalogAnalyzer`): IL-verified extraction for cooldown/haste/charge, multiplier, flat bonus (`Gem_C_Talc`), proc, heal/shield fields, and automatic `ScalingValue` metadata fallback scan.
- **Coverage-weighted multiplicative composition** (`EmpiricalImpactSolver`): combines stat, haste, per-slot `canReceiveCooldownReduction`, gem CD, coverage-weighted conditional modifiers, and flat deltas multiplicatively on the `PostArmor` calibration track.
- **Dream Dust ROI**: pulls native upgrade dust costs (`GameManager.GetSkillUpgradeDreamDustCost` / `GetGemUpgradeDreamDustCost` / shrine `EditSkillTargetInfo.cost`) and ranks by **Build DPS %** or **`%/100 dust` ROI** with strict calibration-first sorting.
- **0-Cost Socket Optimizer** (`SocketOptimizer`): recommends free essence swaps between equipped slots that gain ≥ `1.5%` Build DPS.
- **Ground / Shop Essence Best-Socket Advice**: appends the `#1` and `#2` best slots (with calibrated Build DPS % or cold-start fallback) directly inside unequipped essence tooltips.
- **Side-effect-free stat projection** (`NativeStatProjector`): computes AD/AP/MaxHP/Crit/Haste/AttackSpeed deltas without mutating live hero stats or stateful essences (e.g. `Gem_L_Supersymmetry`).

### Procedural UI & Multiplayer Sync
- **Zero-AssetBundle procedural uGUI** (`PinnedCombatHud` + `CombatInsightWindow`) with pooled card views (no per-tick `Destroy` churn), native icons/fonts, live 30-second DPS sparkline, and **lossless binary+Deflate sync v6** (`CombatSyncProtocol` / `CombatSyncService`) including boss damage, 30-bucket client sparklines, localized support keys, dual-track epochs, and `SlotCanReceiveCdr`.
- **Auto-Cast Target Control** (`AutoCastController`): classifies friendly skills via native `targetValidator.targets` and `DescriptionTags.Heal | Shield` first, stores actual replacement targets, and runs host/server-authoritative by default.

## All 13 Official Languages

Automatically follows `DewSave.profileMain.language` (falling back to `DewLocalization.GetRecommendedSupportedLanguage()` → `en-US`) with **283 embedded keys × 13 languages = 3,679 entries** via a zero-dependency JSON parser:

`en-US` · `zh-CN` · `zh-TW` · `ja-JP` · `ko-KR` · `ru-RU` · `de-DE` · `fr-FR` · `es-MX` · `it-IT` · `pt-BR` · `pl-PL` · `tr-TR`

- Switch language live inside **Settings (`F7`)** (cycles `Auto` + all 13 codes).
- Community / custom overrides: drop JSON files at `<persistentDataPath>/ShapeOfDreamsSkillControl/Localization/<lang>.json` (e.g., `en-US.json`, `de-DE.json`) and click **Reload** in Settings.

## In-Game Controls

- `F7`: toggle the Combat Workbench window (customizable via live hotkey capture in Settings).
- `F6`: reset run, map, and room counters (customizable in Settings; guarded when typing in input fields).
- `Esc` pause menu: click **Combat Insight**.
- Console commands: `sod_skill_control`, `sod_skill_stats_reset`, `sod_skill_control_save`.

## Build, Validate & Deploy

Requires C# 5.0 via .NET Framework `csc.exe` (strictly compatible with all Unity Mono builds):

```powershell
# Validate all 283 localization keys x 13 languages (0 missing, 0 placeholder mismatch)
powershell -NoProfile -ExecutionPolicy Bypass -File .\mods\skill-control\scripts\check-localization.ps1

# Build all mods in the monorepo
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-all.ps1

# Build and deploy skill-control to the local game Mods/ folder
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-local.ps1 -Mod skill-control
```

Output DLL: `mods/skill-control/bin/Release/ShapeOfDreamsSkillControl.dll` (embeds `localization/catalog.json` as `ShapeOfDreamsSkillControl.Localization.json`).
