# Lane Wars – Architecture

This document fixes the contracts between the simulation, the Godot client, the data files and the art. Details inside one area belong to that area's own doc (`SIM_API.md`, `ART_BIBLE.md`, …); if they contradict this file, this file wins until it is changed on purpose.

## 1. Overview

```
 game/data/*.json ──► LaneWars.Sim  (pure C#, deterministic, integer math)
                          │  state (read-only) + events per tick
                          ▼
                      game/  (Godot)  view, UI, input, audio, VFX
                          │  commands: PlaceBuilding, UpgradeBuilding
                          └──────────────► back into the simulation
```

- The **simulation** owns all game rules. It knows nothing about rendering.
- The **client** owns everything a player sees and hears. It never changes game state directly; it sends commands and draws what the simulation reports.
- The **auto-battle tool** drives the same simulation without Godot to play thousands of AI-vs-AI matches.

## 2. Decisions taken (beyond the design doc)

| Topic | Decision |
|---|---|
| Engine | Godot 4.7.2 .NET, C#, Forward+ renderer |
| Mode | 1v1, player vs AI with three difficulty levels; either side can be either race |
| Simulation rate | 20 ticks per second, fixed |
| Number format | Integers only. Distances in millimetres (1 m = 1000), time in ticks |
| Field | 140 m × 24 m, 2 m build cells, build zone 18 × 12 cells per side, lane 68 m (all in `map.json`). Build cells are player-local and mirrored by the map |
| Data units | Times in ms (multiples of 50), speeds in mm/s; the loader converts to ticks. Unknown JSON fields are rejected |
| Join keys | Unit, building, projectile and ability ids are the keys for models, effects and sounds |
| AI | Runs inside `Match.Step` through `IAiController`, so it is part of the deterministic simulation |
| Lockstep readiness | Commands carry the tick they apply on; state has a checksum |
| Axes | Sim X runs along the lane (player 0 at low X, player 1 at high X), sim Y runs across it. In Godot: sim X → world X, sim Y → world Z, up is world Y. 1 m = 1 Godot unit |

## 3. Simulation (`src/LaneWars.Sim`)

### Determinism

The same data, seed and command list must give the same checksum on every run and machine.

- No `float`, `double` or `decimal` in simulation state or rules. Percentages are integers (150 = 150%); use `long` for intermediate products.
- No `System.Random`, clocks, threads, or environment access. One seeded integer RNG owned by the match.
- Iterate entities in a fixed order (by id). Never depend on hash-set or dictionary enumeration order.
- No allocation-heavy code in the per-tick path (no LINQ there); late game has several hundred units.
- A spatial grid answers "nearest enemy in range".

### Public surface (the shape; `docs/SIM_API.md` has the details)

- `GameData.Load(IReadOnlyDictionary<string, string> jsonByFileName)` – the caller reads the files, so the same code works with Godot's `res://` and with plain disk access. Loading validates the data and reports every problem with file and field.
- `Match` – created from `GameData` and a `MatchConfig` (seed, race per player, AI per player).
  - `Enqueue(Command)` – `PlaceBuilding(player, buildingTypeId, cell)`, `UpgradeBuilding(player, buildingEntityId, upgradeId)`. Invalid commands are rejected with a reason and never throw.
  - `CanPlace(player, buildingTypeId, cell)` – the client's placement preview asks this.
  - `Step()` – advances one tick.
  - Read-only state: players (gold, income, special resource, race), units, buildings, projectiles, castle HP, round and series score. Every entity has a stable integer id.
  - `Events` – what happened in the last tick, for animation, VFX, SFX and UI: unit spawned / died, attack started, damage dealt (with amount, attack and armor type), projectile fired / hit, heal, ability triggered, building placed / completed / destroyed, gold tick, bounty, resource produced, round ended, match ended.
  - `Checksum()` – hash of the full state.
- `IAiController` – produces commands from the read-only state; has its own seeded RNG.

### Tests

Every rule in GAME_DESIGN.md has a test: combat matrix, income, costs, each ability, each race mechanic, win condition, best of three. Plus a determinism test (same seed twice → same checksum each tick) and a soak test (two AIs, full match, no exception, ends in bounded time).

## 4. Data (`game/data`)

JSON, one file per kind: `combat.json`, `economy.json`, `map.json`, `races.json`, `units.json`, `buildings.json`, `upgrades.json`, `ai.json`. Ids are `snake_case` and are the join key everywhere: data, model file names, VFX and SFX names. The simulation lead owns the schema and documents it in `docs/DATA.md`. Values marked TBD in the design doc are proposed there and tuned with the auto-battle tool.

Fixed ids:

| Race | Units | Buildings |
|---|---|---|
| `highmark` | `militia`, `longbowman`, `knight`, `monk`, `trebuchet` | `barracks`, `archery_range`, `stable`, `monastery`, `siege_workshop`, `market`, `guild_hall`, `quarry`, `farm`, `mill`, `bakery`, `highmark_castle` |
| `verdant` | `thornling`, `seedcaster`, `mossback_treant`, `bloom_oracle`, `elder_walker` | `bramble_nest`, `pollen_spire`, `root_hollow`, `moonpetal_shrine`, `ancient_seed`, `sap_well`, `verdant_castle` |

## 5. Client (`game/`)

- Loads the JSON, creates a `Match`, steps it from a fixed-step accumulator, and interpolates entity positions between ticks for smooth motion at any frame rate.
- Views are created and removed from simulation events; they hold no rules.
- Must stay above 60 FPS at 2560×1440 with 600 units on screen on the dev machine (i7-12700K, RTX 3080). The unit rendering approach is chosen by measuring, not by assumption.
- Command-line switches for checking without a human, all after `--`:
  - `--autoplay` AI vs AI in the real client, `--seed=N`, `--speed=N`
  - `--shots=<dir>` save a fixed set of screenshots and quit
  - `--viewer=<glb or id>` turntable screenshots of one asset in game lighting
  - `--stress=N` spawn N units and print frame times

## 6. Art (`art/blender` → `game/assets`)

Every model is generated by a Blender Python script and exported as binary glTF. Scripts are the source; `.glb` files are build output that is committed so the game runs without Blender.

| Kind | File | Requirements |
|---|---|---|
| Unit | `game/assets/models/units/<unit_id>.glb` | Origin at the feet, faces +Z, real-world metres. One armature. Animations named `idle`, `walk`, `attack`, `death`; plus `cast` for healers. `idle` and `walk` loop |
| Building | `game/assets/models/buildings/<building_id>.glb` | Origin at ground centre, front faces +Z, fits its footprint from `buildings.json`. Optional looping `work` animation |
| Prop / environment | `game/assets/models/env/<name>.glb` | Origin at ground centre |
| Projectile | `game/assets/models/projectiles/<name>.glb` | Points along +Z, origin at centre |

- **Team colour:** every unit and building has a material named exactly `TeamColor`. The client replaces it per side (blue / red), and the replacement multiplies by vertex colour (the faces carry shading in `COLOR_0`). Nothing else on a model uses the team colour.
- **Materials by name:** `Palette` (vertex colour as albedo), `TeamColor`, `Glow` (emissive, for sap, magic, fire). Shading is baked into `COLOR_0`; there are no image textures.
- **Sidecar metadata:** every glb has `<id>.meta.json` next to it with walk stride, attack hit time, loop flags, bounds and attach points (`overhead`, `projectile_origin`, `spawn`). The client reads it; nothing about an asset is hard-coded in C#. The glb files carry no loop flags; the client sets looping from the sidecar.
- **Timing comes from the sidecar, never from a convention.** Most units hit at 0.40 s of a 1.0 s `attack`, but the Trebuchet (2.0 s, release at 0.80 s) and the Elder Walker (1.4 s, hit at 0.60 s) differ. The simulation decides when damage happens; the client scales the clip so the sidecar's hit time lands on that moment.
- **Extra clips:** `charge` (Knight, loops), `cast` (Monk, Bloom Oracle), `regen` (Mossback Treant, loops, replaces `idle` while regenerating), `work` (some buildings, loops).
- **Rootgrowth:** every Verdant production building has two models, `<id>_sapling.glb` and `<id>.glb`, with the same footprint, origin and attach points. The client swaps them when the building matures.
- **Quarry:** bones `stone_1`…`stone_5` are scaled to zero to hide stones that are not in storage.
- **Budgets:** unit ≤ 1,500 triangles and ≤ 24 bones; building ≤ 4,000 triangles; ≤ 4 materials per model; flat colours from the shared palette, no image textures unless the art bible says so.
- **Style and palette** are defined in `docs/ART_BIBLE.md` by the art lead after the style-lock pass. Every asset has a preview render in `art/previews/`.

## 7. VFX and audio

- Driven by simulation events only. The client maps event + ids to an effect and a sound through a data table, so adding an effect is not a code change.
- VFX: `game/vfx/<name>.tscn` (GPU particles and shaders, stylized, palette-true). SFX: `game/assets/audio/sfx/<name>.wav|ogg`, generated by scripts in `art/audio/`. Sounds have several variations where they repeat often, and the mixer limits how many of one kind play at once.

## 8. Definition of done

A task is done when the solution builds without warnings from the task's own code, all tests pass, the result was run or rendered and looked at, and the owning doc is updated. Unfinished or doubtful parts are reported as such, never hidden.
