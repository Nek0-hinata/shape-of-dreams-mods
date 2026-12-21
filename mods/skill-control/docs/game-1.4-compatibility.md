# Game 1.4 compatibility

Validated on 2026-10-10 against the installed Steam game `r.1.4.0.13_s`, build `25415397`, whose Player uses Unity `6000.0.77f1`. Mod assembly version: `0.4.14.0`. The official [1.4 update notes](https://steamcommunity.com/app/2444750/allnews/) identify eight new essences, Inversion's fixed 20% cooldown penalty, and Shatter's elemental-conversion fix. The installed assemblies and RawData are the calculation authority.

## Added support

| Essence | Supported preview | Boundary |
| --- | --- | --- |
| 烹饪 / Culinary | Native quality-scaled ingredient probability and kill window | No invented gold, stat gain or DPS |
| 解放 / Liberty | AD/AP/health grants and duration, separate normal/Ultimate branches | Native “increased by 200%” means triple; existing temporary buffs are not upgraded in place |
| 超对称 / Supersymmetry | Barrier ratio and base capacity, cast cost and recharge delay | Capacity uses host-only pre-conversion health; unavailable client state is withheld; base capacity excludes shield processors |
| 操控 / Control | Quality-scaled slow and duration | Immune targets excluded; slow does not imply Stun/Freeze |
| 炼制 / Crucible | Crit grant, damage/healing bonus per stack, maximum bonus and stack cap | No assumption of full charge; crit/cast timeline is not simulated |
| 刺猬 / Hedgehog | Per-tick damage, normal/empowered DPS, aura lifetime and empowerment window | No total for refreshed auras or invented tick count at low frame rates |
| 轻盈 / Lightweight | Haste, cooldown factor, damage reduction, loadout cooldown rebasing and reactions | Healing is not reduced; inherited damage is not reduced twice |
| 滑动 / Slippery | Speed grant, scaling coefficient and damage bonus at actual speed | Includes current speed/slow effects once; clamps below-base speed to zero |

The independent catalog has **94 of 103 entries and 260 formulas**, with no missing schema tokens in the validation run. This is effect coverage, not complete combination simulation. The compiled reaction catalog now has **29 contracts**, adding Shatter, Lightweight and Slippery.

Shatter's branch uses the element after Sulfur/Inversion. Native priorities are `-2000` and `-1000`, respectively. Shatter requires an eligible cast, checks its cooldown at cast start, and respects inherited amount flags. Independent Ricochet attacks do not inherit eligible-cast bonuses. Abyss conversion remains excluded. Inversion's cooldown comes from the current native `cooldownAmp` field, which is fixed at 20% in this build rather than extrapolated from older data.

## Runtime and build compatibility

- Final damage/heal/shield hooks bind exact signatures and positional arguments, tolerating parameter-name changes.
- Contribution instrumentation rejects a missing native processor invocation instead of silently reporting a successful patch with no contributions.
- Equipment, quality and memory-level reset hooks are registered alongside the other isolated patches.
- Startup diagnostics record both the game version and Unity version.
- `build.ps1 -GameDir <installation>` supports other Steam libraries. Production builds compile only the runtime source directories, excluding Unity editor files and backup/test sources. The project file also excludes these directories and references compression explicitly.

Existing host-authoritative damage recording and localized source resolution use the game's final events and live types, including new traveler/memory classes. This does not claim that every new multi-stage memory can be condensed into a single predicted hit.

## Validation

`qa-review-1.4-compat/run-tests.ps1` uses a separate Unity project and a fixed DLL, avoiding shared-project and shared-output conflicts. **423 checks passed, 0 failed**; the included legacy combat/skill suite reports **24 checks passed**. All **21 patch classes** install against the installed game assemblies, including equipment reset hooks and the guarded processor transpiler. Culinary probabilities and Lightweight cooldowns are compared directly with native getters at qualities 20, 100 and 200.

Tests also cover normal/Ultimate Liberty multipliers, Control probability normalization, Crucible caps, Hedgehog cross-prefab formulas, Shatter conversion/cooldown/inheritance, Lightweight repeated-hit reduction, Slippery current-speed reads, and Supersymmetry host/client boundaries. They leave global tooltip override and live gameplay state unchanged.

The fixture runs in Unity Editor `6000.0.58f2`, loading current game assemblies. It confirms code and Harmony compatibility, **not a live multiplayer session or full visual/combat acceptance in the `6000.0.77f1` game Player**. No save was modified and no actual equipment, damage, or purchases were applied in the running game. Actual arbitrary-loadout observation remains host-only; prediction still excludes unmodeled traveler modifiers, complete cooldown timelines, spatial selection and subsequent Glacial Core emission.
