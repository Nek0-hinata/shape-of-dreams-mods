# Skill Control & Combat Insight

An independent Shape of Dreams mod that controls friendly auto-cast targets and replaces the old damage meter with a host-authoritative combat ledger.

## In Game

- `F7`: open or close the full Skill Control & Combat Insight window.
- `F6`: reset all run, map, and room combat counters.
- `Esc`: open the pause menu, then choose **战斗洞察 / Combat Insight**.
- `sod_skill_control`: console command that toggles the full window.
- `sod_skill_stats_reset`: console command that resets combat counters.

The compact right-side HUD is available during a run and can remain pinned without blocking normal play. It supports four display modes: all players' skills, player ranking, team ranking plus the local player's detailed skills, and local-player-only skills. Its scope can be switched between the whole run, current map, and current room. The full window opens on Damage Ledger first. The full window and HUD have independent font-size controls; HUD width, height, row height, row count, opacity, and screen offsets are also configurable.

The UI initializes independently from gameplay patches. Each Harmony patch is applied in isolation, so a game update that invalidates one combat hook does not disable the hotkeys or the rest of the interface.

In 0.4.14 the UI bundle is resolved from the active mod's content directory, including Steam Workshop folders on any Steam library drive. The game's in-memory DLL loading leaves `Assembly.Location` empty; a local development installation must not hide a missing Workshop bundle. Failed UI loads clean up partial objects and retry every five seconds; F7 and the console command also retry immediately while preserving the requested window state.

## Upgrade Preview

- 0.4.14 adds game 1.4 support for all eight new essences: Culinary, Liberty, Supersymmetry, Control, Crucible, Hedgehog, Lightweight and Slippery. Lightweight joins cooldown rebasing and damage reductions; Slippery reads the actual movement-speed multiplier. Shatter reaction scenarios select the converted element, require an eligible empowered cast, honor its cooldown and preserve amount/cast inheritance. See [game 1.4 compatibility and validation](docs/game-1.4-compatibility.md).
- Local 0.4.13 compiles equipped rules into event dispatch lists and conversion priorities. Inversion now participates in reaction upgrades, including Sulfur conversion order and inherited Ricochet amounts. Charcoal uses probability branches and Burn state at impact; both single- and two-target upgrade scenarios average independent outcomes. Barrier predictions explicitly exclude traveler modifiers. The 26 modeled rule contracts are an extensible foundation, not complete simulation of all 86 essences; see [the implementation and remaining scope](docs/dynamic-calculation-design.md).
- Local 0.4.12 adds **动态实测 / Live results** to equipped tooltips. On the local host, native damage, effective self-healing and shields are recorded without an essence whitelist; hold Show Details for whole-loadout results, overheal and sources. Records reset with equipment, quality/level and room changes, retaining up to 512 outcomes from the last 60 real seconds. These are observed totals under actual combat conditions, not full-cast totals, isolated essence contributions or upgrade predictions. Existing projectiles, persistent effects and external buffs may still participate after a swap. Prediction coverage is unchanged; see [the dynamic calculation design](docs/dynamic-calculation-design.md).
- Local 0.4.11 adds explicit cast IDs, per-cast Talc first-victim state and cooldown arming, per-target armor inputs, and opt-in event traces for native combat comparison. Talc joins supported reactions; its tooltip states the ready-at-cast/first-hit assumption. An isolated native combat suite checks individual hit counts, targets, amounts and proc coefficients. This is incremental combination coverage, not a claim that every build is fully simulated.
- 0.4.10 adds a separate two-target Ricochet/Pain scenario with probability averaging, new-target armor/vulnerability and native proc coefficients. Guidance overheal can chain into Glass. Overload is limited to eligible cast ancestry; independent essence attacks do not inherit it. Talc's unresolved cast/victim condition and other unsupported same-slot effects are visibly excluded. Eight projectile sources are supported; this is not full coverage of every combination of the 86 catalog entries. Two native combat fixture runs and 280 automated checks passed; see the reaction design for remaining limits.
- In 0.4.9, the hovered projectile essence uses its own damage/proc seed. Other normalized scenarios use the memory's elemental tags; cross-slot Glass/Core and conditional bonuses cannot create a fictional Cold seed. Ambiguous mixed/support-only sources are withheld. Only contributing rules are listed, separately for this slot and other slots.
- Burn/control comparisons are shown only when they change current or projected results. Required target conditions stay visible. Hold the game's existing **Show Details** binding for exclusions and additional calculation limits. A hover-lock/linked-term interaction is planned separately in [the tooltip interaction proposal](docs/tooltip-interaction-proposal.md).
- In 0.4.8, ordinary memory tooltips keep a compact essence summary. Inspect an essence icon for full conditional reaction scenarios. Unequipped essence tooltips use the local hero for available independent formulas and explain that slot synergies require equipment.
- Scorched uses the game's integer projectile rounding and solo/multiplayer projectile caps; surplus projectiles merge into projectile strength rather than remaining fractional shots.
- Upgrade Well and equipped tooltips show current values and upgrade differences without modifying equipment, stats, saves or the global tooltip level override. Upgrade and everyday preview settings remain independent.
- On game `r.1.4.0.13_s`, essence effects are modeled explicitly for 94 of the 103 exported catalog entries, covering 260 displayed formulas. This counts independent effect coverage, not fully simulated builds. Nine entries, including the Guiding Compass states, remain outside the independent catalog.
- Every essence is evaluated independently: healing memories, multi-stage memories and unequipped essences do not require an estimated skill hit to show their own effects. Missing character-dependent values remain unavailable rather than becoming zero.
- The calculator reads actual gem fields and the corresponding projectile/status-effect prefabs. Arithmetic, cross-prefab formulas, maximum-health scaling and verified quality-dependent probability formulas are supported. Exported basic formulas are a fallback; exports missing bonus-health, armor or crit terms are rejected.
- Direct healing, healing per tick and over a full duration, ordinary/conditional barriers, damage-to-healing, excess-healing-to-barrier and Glacial Core's healing-to-damage conversion have distinct labels. Values are base effects at current stats; actual healing is capped by missing health and independent rows exclude extra modifiers; the loadout section names the included damage/healing amplifiers.
- Conditional branches replace one another where the game does: Shatter's normal/Light bonus, Charcoal's normal/burning damage, and cold/normal barrier or heal variants are separate. Twilight includes consumed stacks. Wound's final attack replaces added-hit damage with the explosion.
- An optional single-hit damage scenario includes only its explicitly listed effects: Talc, Sulfur, Inversion, Overload, Shatter, Apathy, Blossom, Pain, Accuracy, Might, Umbra, Divine Faith and Embertail. Talc precedes multipliers; Apathy includes other equipped slots. Reaction chains prevent repeated instances per path while allowing Pain/Accuracy cross-reactions. Element-order ambiguities suppress the combined scenario.
- Essence scenarios do not infer sustained DPS from a memory's cooldown: independent cooldowns, taking damage, basic attacks, random projectiles and conditional procs require actual events. Effects outside the listed scenario are not silently added to its total.
- Skill upgrade previews retain per-component damage, count-only upgrades and cooldown-adjusted estimates where available. Ambiguous components remain separate; historical combat averages never substitute for current formulas.
- Localized display names and full runtime type keys are separate, matching the actual RawData keys. Reused tooltips replace prior appended previews without duplication.

- Cooldown/charge and defense/movement effects now include Efficiency, Direness, Metal, Opportunity, Virtuousness, Paranoia, Flow, Momentum, Quicksilver, Flexibility, Protection and Panic. Charges use exact quality thresholds, not fractional casts.
- Loadout previews preserve the live memory cooldown and other active modifiers, replace known existing factors once, and multiply the requested factors. Direness uses current health; Paranoia/Panic assume their activation windows. Special ultimate/non-reducible configurations are not assigned ordinary cooldown estimates. Missing synchronized bonus state withholds the effective upgrade seconds.
- Flow previews propagate flat or full-cooldown-relative reductions to other essences in the actual slot, clamping remaining cooldown at zero. Opportunity also routes through Dodge and any Flow equipped there. Event rates are not invented.
- Independent damage/healing components can show applied loadout amplifiers, including Guidance, Overload, Divine Faith and Embertail for healing and the listed damage modifiers. Current stacks and nearby-burning counts are used. Might/Perfect quality changes propagate supported AD/AP/health/crit/haste deltas without mutating live stats, including into an identifiable skill hit.
- Protection and movement scenarios preserve other active armor/speed/slow effects and replace the matching expiring status with one newly created effect. They do not instantly upgrade an existing buff. Flexibility separates armor-reduced immediate damage from deferred Pure damage; multiple Flexibility instances are not flattened into one invented reduction.
## Skill Control

- Rewrites targets only inside detected Bismuth auto-cast and Paranoia-triggered cast scopes.
- Mass Cleanse has a dedicated self-target rule at the actual cast queue plus a short delayed-instance guard.
- Cleanse-like skills prefer self; other friendly buffs can prefer self or low-health allies according to the selected policy.
- Manual casting is left unchanged.
- Target rewrites run on the host/server by default to avoid multiplayer desynchronization.
- Skill, gem, and star names follow the game's current localization whenever the game exposes a localized name.

## Combat Ledger

- Player filtering and HUD player totals use all rows available in the local ledger before limiting the number displayed. Remote ledgers remain subject to the host's network snapshot limits.
- HUD average DPS and detail scope DPS divide damage by elapsed real time for the selected scope, including pauses and time outside combat. They are not active-combat DPS. Sampled level gains compare the captured formulas to their previous level and are not predictions for the next purchase.

- Uses the host's final `Actor.InvokeOnDealDamage(EventInfoDamage)` event as the authoritative damage record.
- During normal play the host sends compressed row deltas and authoritative summaries; clients merge and calculate run/map/room ledgers locally.
- Full snapshots are reserved for join, scope reset, and 30-second calibration. Sequence gaps wait for the next calibration instead of applying inconsistent totals.
- No combat payload is serialized when the host has no remote clients. Payload and row limits keep long runs below Mirror's single-message string ceiling.
- Tracks whole-run, current-map, and current-room totals.
- Persists the whole-run ledger under the game's own `runId`. Loading or continuing the same run restores that ledger; another run receives a separate ledger.
- Stores run ledgers only under `ShapeOfDreamsSkillControl\Runs`. It does not read, modify, or embed data in game saves or Shape of Dreams Save Manager slots.
- Groups by player, skill, secondary source, damage type, element, crit, DoT, and AoE.
- Separates pre-defense damage, post-armor damage, effective health damage, shield damage, overkill, armor prevention, and immunity prevention.
- Records physical, magic, and pure damage independently for every source chain.
- Resolves skills with the active game configuration and language. Localization keys and internal actor class names are rejected from normal display; basic attacks, monster attacks, and elemental effects use readable localized fallbacks.
- Shows formula coverage, actual formula levels, per-hit generated damage, only the non-zero base/level/AD/AP/defensive-stat contributions, and both absolute and percentage upgrade gains when those values are observable. Zero coefficients are treated as "not participating" instead of misleading damage values.
- Instruments real damage processor delegates. **Pipeline delta** is the exact before/after change caused when a modifier enters the damage-processing chain. **Resolved delta** estimates how much of that change became final effective damage after defense, shields, and immunity.
- Writes a bounded session log under `ShapeOfDreamsSkillControl\logs` in the game's persistent-data folder, including mod exceptions and five-second multiplayer payload/timing summaries.

## UI Architecture

The production combat UI is an owned Unity uGUI + TextMeshPro prefab stored in an AssetBundle. It does not use IMGUI, `DewGUI`, or `Dew.UI` windows. At runtime it reuses the game's current body and heading fonts, then applies the mod's own stable layout and controls. Upgrade and current-build previews extend the game's native `Dew.UI` tooltips without replacing their layout or opening another window.

The UI bundle is built with Unity `6000.0.58f2`. Game `r.1.4.0.13_s` now uses Unity `6000.0.77f1`; the earlier Player validation does not constitute full visual acceptance on the newer engine. The generated bundle is:

```text
assets\shapeofdreamsskillcontrol_ui.bundle
```

## Build

Build the runtime assembly against the default Steam installation:

```powershell
.\build.ps1
```

Output:

```text
bin\Release\ShapeOfDreamsSkillControl.dll
```

To regenerate the prefab and AssetBundle, open `ui-project` with Unity `6000.0.58f2` and run `Shape of Dreams > Build Mod UI Bundle`. The preview renderer uses the same generated prefab, not a separate mock implementation.

## UI Validation

The generated prefab is rendered and inspected at `1920x1080`, `2560x1440`, and `3840x2160`. Full 2K/4K captures and 4K native-pixel crops are kept under `qa\ui`.

The production AssetBundle is also loaded by a clean Unity `6000.0.58f2` Windows Player. The validator checks the prefab hierarchy and all core control types. A D3D11 4K pass must complete without missing scripts or unsupported UI/TMP shaders before release.

## Conditional reaction previews (0.4.7)

Fire/Cold and related essence chains now use a deterministic event evaluator, with separate damage, barriers, theoretical/effective healing and pending Glacial Core damage. Standardized 100-damage scenarios and individual extra-attack scenarios state their assumptions; they are not full-cast damage or DPS. Automatic Burn stacking/DoT and subsequent batched Core shots remain outside the current model.

See [the reaction algorithm and coverage design](docs/essence-reaction-design.md) for supported rules, source inheritance, cooldown behavior and limits. The independent formula catalog is now 94 of 103 entries on game 1.4; this is not a claim of complete interaction coverage.
