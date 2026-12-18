# Client

The Godot project in `game/`: rendering, camera, UI, effects and sound. This stage is the foundation that does not depend on the simulation: it shows the battlefield, draws and animates units and buildings, and has the plumbing for effects, sound and UI. It contains no game rules and has **no reference to the simulation project yet**.

Read `docs/ARCHITECTURE.md` first; this file only adds what is specific to the client.

## 1. Running it

Build with `dotnet build game/LaneWars.csproj` (not the whole solution). After adding asset files run `"$GODOT" --headless --path game --import` once (`tools/env.sh` exports `GODOT`).

Every windowed run from an agent goes through `tools/capture.sh <switches>`: it puts the window off-screen and unfocusable. A person can also just open the project in Godot and press F5.

All switches come after `--` (the capture script adds it). `--help` prints this list.

| Switch | What it does |
|---|---|
| (none) | Sandbox: the battlefield with a small scripted demo battle and the example HUD. No simulation |
| `--shots=<dir>` | Saves the fixed screenshot tour (10 PNGs) and quits |
| `--viewer=<id or path>` | Asset viewer: contact sheets and a contract report for one model, then quits. An id is looked up in `assets/models/{units,buildings,env,projectiles}`; `standin` is the code-built test unit |
| `--stress=N[,N…]` | Rendering scale test: N animated units, prints frame times, writes `stress.json` and a screenshot per run, quits. `0` measures the empty battlefield |
| `--renderer=instanced\|nodes\|both` | Unit rendering implementation (default `instanced`; `both` only for `--stress`) |
| `--unit=<unit id>` | Unit model for `--stress` |
| `--duration=<s>` | Measuring time per stress run (default 8) |
| `--out=<dir>` | Output folder of `--viewer` and `--stress` (default `out/viewer/<id>` and `out/stress` in the repository) |
| `--size=WxH` | Borderless window of exactly this size, e.g. `2560x1440` for measuring |
| `--quality=high\|low` | Quality preset (default high) |
| `--fullscreen` | Start in fullscreen |
| `--empty` | No demo battle or demo buildings |
| `--grid` | Show the build grid (the placement-mode look) |
| `--labels=0\|1` | Placeholder labels |
| `--outline=0\|1\|<px>`, `--rim=<0..1>`, `--tonemap=…` | Look development options, all off by default (see §4) |
| `--mute` | No sound. `--shots`, `--viewer` and `--stress` are always muted |
| `--run-seconds=N` | Quit the sandbox after N seconds and print one status line (smoke test) |
| `--stay` | Do not quit after an automated mode |
| `--vsync=0\|1` | Override vertical sync (`--stress` turns it off itself) |
| `--autoplay`, `--seed=N`, `--speed=N` | Reserved for the simulation integration; parsed, not used yet |

Examples:

```sh
tools/capture.sh --shots=D:/git/LaneWars/out/shots/tour
tools/capture.sh --viewer=militia --out=D:/git/LaneWars/out/viewer/militia
tools/capture.sh --stress=0,300,600,1000 --renderer=both --size=2560x1440 --unit=militia
tools/capture.sh --run-seconds=8 --mute
```

Keys in the sandbox: WASD or arrows pan, mouse wheel or PgUp/PgDn zoom (towards the cursor), middle mouse drags the ground, 1 / 2 / 3 (or Home / End / Space) jump to own base / enemy base / centre, G grid, F3 placeholder labels, F6 quality high/low, F8 edge scroll on/off, F9 HUD, F11 or Alt+Enter fullscreen, F12 screenshot. The input map is built in `app/InputSetup.cs`, not in the project settings.

## 2. Structure

Everything is built in C#. The only scene file besides the example effect is `Main.tscn`, which is one node with `app/Main.cs` attached. To change something, edit the class that builds it.

```
Main (app/Main.cs)
├─ World
│  ├─ Look            environment, sun, post-processing          world/Look.cs
│  ├─ Battlefield     ground, dressing, castles, build grid      world/Battlefield.cs
│  ├─ StrategyCamera  camera rig and audio listener              camera/StrategyCamera.cs
│  ├─ Effects         pooled world-space effects                 fx/EffectSpawner.cs
│  └─ DemoContent     stand-in for a match (sandbox, shots)      modes/DemoContent.cs
├─ Services
│  └─ Audio           pooled sound playback                      fx/AudioPool.cs
├─ Ui (CanvasLayer)   theme, HUD root, example top bar           ui/UiRoot.cs
└─ Mode               SandboxMode / ShotsMode / ViewerMode / StressMode
```

| Folder | Contents |
|---|---|
| `app/` | Boot (`Main`), command line, input map, quality presets, screenshot helper |
| `world/` | Battlefield layout from data, ground, dressing, placeholders, lighting, colour palette |
| `camera/` | The strategy camera rig |
| `render/` | Model loading, sidecar reader, team colours, the unit renderer interface and its two implementations, the bake step, the stand-in unit |
| `fx/` | Event table, event presenter, effect pool, audio pool, `event_table.json` |
| `ui/` | Theme, vector icons, HUD root, the example top bar |
| `modes/` | What the program does after boot: sandbox, shots, viewer, stress |
| `shaders/` | Ground, props, team colour, instanced units, two effect shaders, the optional outline pass |
| `vfx/` | Effect scenes, one file per effect id |
| `assets/fonts/` | Cinzel (headings) and Alegreya Sans (text), both under the SIL Open Font License, licence text next to each |

`Main.Instance` gives access to the long-lived parts: `Look`, `Battlefield`, `Rig`, `Effects`, `Audio`, `Presenter`, `Ui`, `Quality`, `Args`. `Main.Quit()` is the one way out: it clears the caches so Godot exits without leak messages.

### Axes

Simulation X is world X and simulation Y is world Z; one metre is one unit; millimetres divide by 1000 and nothing else. Player 0 is at low X, which is the left of the screen. The camera stands at +Z and looks towards −Z. Models face +Z. A yaw of 0 faces +Z and positive yaw turns towards +X, so a unit of player 0 marching at the enemy has yaw +π/2 (`Facing.March`, `Facing.Yaw`).

### Battlefield layout

`BattlefieldLayout.FromData()` reads `game/data/map.json` (cell size, zone columns and rows, lane length, castle cell) and the footprints in `game/data/buildings.json`, with the same geometry rules as the simulation's `MapDef`: player 0's build zone starts at X = 0, the lane lies between the zones, and a player's grid columns are counted from that player's own back edge. With the current data the field is 140 × 25 m: two 35 × 25 m build zones (14 × 10 cells of 2.5 m) and a 70 m lane. Ground shader, dressing, camera limits, grid and castle positions are all derived from this object, so a change in `map.json` needs no code change. `Provisional()` is only the fallback when the file is missing.

The trees, bushes, rocks, fields and standing stones around the field are generated in `world/Dressing.cs` and are placeholders for the environment art. Missing buildings and the Verdant castle are grey boxes with a team-coloured roof and a floating "placeholder" label (`world/Placeholders.cs`). When a model with the right id appears in `assets/models/`, it replaces the placeholder without a code change.

## 3. Models

`render/ModelLibrary.cs` loads `assets/models/<kind>/<id>.glb`, imported or straight from the file. At load it does three things the asset contract asks of the client:

- turns on vertex colour as albedo for every material whose mesh has colours. Godot's glTF importer leaves this off, so in the Godot editor the models look white; in the game they are correct;
- sets looping from the sidecar `<id>.meta.json` (`render/ModelMeta.cs`), with the names `idle`, `walk`, `work` as fallback for a model without one;
- raises the emission energy of materials named `Glow` to one in-game value (`ModelLibrary.GlowEnergy`).

`render/TeamColors.cs` replaces every surface whose material is named `TeamColor` with one shared material per side (`shaders/team_color.gdshader`): team colour × vertex colour. Blue is `#3f6fd8`, red is `#d43d3a`; the two have the same luminance.

`ModelMeta` also exposes the height, the attach points (`overhead`, `hit`, `projectile_origin`, `spawn`), `hit_seconds` and `stride_m`. The renderers use `overhead` for `UnitHeight`; the rest is for the match view.

### Asset viewer

`--viewer=<id>` writes into the output folder:

| File | Shows |
|---|---|
| `01_turntable.png` | Eight views around the model in game lighting. The 0° tile must show the front |
| `02_teams.png` | Blue and red side by side |
| `03_game_camera.png` | The model at four zoom distances, cropped 1:1, so it is seen at real game size |
| `04_animations.png` | Four frames of every animation (units) |
| `05_instanced.png` | The same pose drawn by both unit renderers (units). They must look the same |
| `report.txt` | Triangles, bones, materials, animations, and `[ok]` / `[FAIL]` lines for the asset contract: budgets, `TeamColor`, required animations, origin, sidecar present and matching the file, building fits its footprint from the data |

## 4. Rendering

Forward+ renderer. Presets are in `app/Quality.cs`; a preset is a record, so adding a setting is one field, two values and one line in `Apply`.

| | High (default) | Low (F6 or `--quality=low`) |
|---|---|---|
| Anti-aliasing | MSAA 4× | FXAA |
| Shadows | 4096, soft filter | 2048, cheaper filter |
| SSAO | on | off |
| Glow | on | off |
| Dressing density | 100 % | 45 % |

The look (`world/Look.cs`): one warm sun and cool sky ambient, Filmic tonemapping, mild depth fog that only touches the far background, debanding on. The sun uses a single orthogonal shadow split that the camera rig refits every frame to exactly what is on screen, and the camera keeps tight near and far planes; together these keep shadows sharp at any zoom and avoid depth fighting. The ground is one plane with a procedural shader (`shaders/ground.gdshader`): lane dirt, the two yards and grass, with a different palette for each race's half (`world/SideLook.cs`) blended at the middle. The build grid and the placement preview are part of that shader and only visible when switched on (`Battlefield.SetGridVisible`, `SetPlacementPreview`).

**Outline and rim light were evaluated and are off.** A screen-space depth outline (`shaders/outline_post.gdshader`, `--outline=1`) and a rim light on units (`--rim=0.5`) were compared against the plain image in the tour shots and in 1:1 crops at four zoom distances. At a thin line the difference is hardly visible at game size; at a thick line the units get a pale halo and props are outlined too. Units already separate from the ground through team colour, shadow and SSAO. Both remain as options in case later art changes the picture.

### Camera

`camera/StrategyCamera.cs`. Field of view 34°, pitch 44° when close rising to 58° when far, zoom from 16 m to the distance at which the whole field fits the window width (about 140 m at 16:9), default 62 m. Movement and zoom are smoothed; the focus is clamped to the field and the clamp tightens as the camera zooms out. `Snap`, `MoveTo` (tweened, used for scripted shots) and `JumpTo` take a `CameraShot`. At 1920×1080 a soldier is about 40 pixels tall at the default zoom and about 16 at the farthest. The audio listener sits above the point the camera looks at, not at the camera.

### Unit rendering: two implementations, measured

All unit drawing goes through `render/IUnitRenderer.cs`: `Spawn`, `SetTransform`, `Play(animation, speed)`, `SetTeam`, `Flash`, `SetOpacity`, `Remove`. Handles are ints.

- **`NodeUnitRenderer`**: one instance of the model scene per unit, each with its own `Skeleton3D` and `AnimationPlayer`. Simple, and the reference for correctness.
- **`InstancedUnitRenderer`**: one `MultiMesh` per unit type. At first use a unit type is baked (`render/UnitBaker.cs`, 10–100 ms): all meshes merged into one, materials flattened into per-vertex values, and every animation sampled at 30 frames per second into a texture of bone matrices. The vertex shader (`shaders/unit_instanced.gdshader`) skins from that texture. Per unit the CPU only writes 20 floats per frame: transform, team colour and opacity, and the animation row with a blend to the previous pose. One draw call per unit type and per shadow pass, regardless of count. Death fade is a dither, so units stay in the opaque pass.

Measured with `--stress`, 2560×1440 borderless, high preset, vsync off, HUD and full battlefield visible, units walking, attacking and idling, 10 s per run. Machine: i7-12700K, RTX 3080, **while other work kept the CPU 60–70 % busy**, so these are pessimistic and the 1 % lows are noisy.

Hero unit `militia` (1,036 triangles, 16 bones):

| Units | Instanced avg | Instanced 1 % low | Nodes avg | Nodes 1 % low |
|---|---|---|---|---|
| 0 (empty field) | 3.83 ms (261 fps) | 135 fps | – | – |
| 300 | 4.28 ms (234 fps) | 125 fps | 7.68 ms (130 fps) | 74 fps |
| 600 | 4.12 ms (243 fps) | 122 fps | 13.46 ms (74 fps) | 52 fps |
| 1000 | 4.66 ms (215 fps) | 127 fps | 22.44 ms (45 fps) | 34 fps |

Budget-limit stand-in (1,390 triangles, 24 bones):

| Units | Instanced avg | Instanced 1 % low | Nodes avg | Nodes 1 % low |
|---|---|---|---|---|
| 300 | 3.99 ms (250 fps) | 111 fps | 7.46 ms (134 fps) | 78 fps |
| 600 | 4.52 ms (221 fps) | 152 fps | 16.17 ms (62 fps) | 37 fps |
| 1000 | 5.19 ms (193 fps) | 144 fps | 33.58 ms (30 fps) | 21 fps |

Other runs: `thornling` with its `Glow` material, instanced, 600 units 3.86 ms (1 % low 191 fps), 1000 units 4.39 ms (134 fps). Low preset, 600 militia instanced: 1.78 ms (1 % low 332 fps). In one earlier run under heavier load the instanced renderer at 600 units dropped to a 1 % low of 62 fps and the node renderer at 300 units to an average of 54 fps; load from other programs moves all of these numbers.

**Decision: the instanced renderer is the default.** It costs well under 1.5 ms for 600 units on top of the empty field and its cost barely grows with count (158 draw calls at any count, against 2,556 for 600 node units). The node renderer misses the 60 fps target at 600 units in its 1 % lows and by average at 1000. The node renderer stays for the asset viewer comparison and as a fallback (`--renderer=nodes`).

Limits of the instanced renderer, by design: animations are sampled, so nothing can be attached to a bone at runtime (effects use the sidecar points instead); a unit is one merged mesh, so per-part hiding is not possible; a new unit type adds a bake of 10–100 ms at its first spawn (pre-bake all types of both races at match load). `Flash` is implemented only in the instanced renderer.

## 5. How the simulation plugs in

Not done in this stage. The intended shape is one new node, a match view under `World`, that replaces `DemoContent` (which is the model for it: it drives the same renderer and presenter calls from a fake battle).

1. Add the project reference to `LaneWars.Sim` in `game/LaneWars.csproj`. Create the `Match` from `game/data` and step it from a fixed-step accumulator in `_Process`.
2. Units: on `UnitSpawned` call `IUnitRenderer.Spawn(unitId, TeamColors.OfPlayer(player), position, yaw)` and keep the handle by simulation unit id. Every frame call `SetTransform` with the position interpolated between the last two ticks. On state changes call `Play`: `walk` with speed `move_speed / (stride_m / walk_seconds)`, `attack` with speed `attack_seconds / attack_period`, `death` once; then fade with `SetOpacity` and `Remove`. Stride, clip lengths and hit time come from `ModelMeta`.
3. Buildings and castles: `ModelLibrary.Instantiate(ModelKind.Building, id, team)` at `layout.FootprintCentreWorld(player, cell.X, cell.Y, w, h)`; fall back to `Placeholders.Building`. Projectiles the same way with `ModelKind.Projectile`.
4. Events: for every event of a tick call `Presenter.Raise(name, worldPosition, qualifier1, qualifier2)`. The names and qualifiers the table expects are listed at the top of `fx/event_table.json`.
5. HUD: push numbers into `Ui.TopBar` (`SetGold`, `SetTickProgress`, `SetSpecial`, `SetCastle`, `SetScore`, `SetMatchTime`).
6. Placement: `Battlefield.SetGridVisible(player, true)`, `SetPlacementPreview(layout.FootprintRect(...), colour)`; turn a mouse position into a cell with the simulation's `MapDef.WorldToFootprintCell`.
7. `--autoplay`, `--seed`, `--speed` are already parsed (`Main.Instance.Args`).

What the client needs from the simulation for this:

- per unit and tick: id, unit type id, player, position, and enough state to choose an animation (moving, attacking with the attack's period, dead). A facing or the current target position, otherwise the client derives yaw from movement;
- the position of the previous tick, or a stable id so the client can keep it, for interpolation;
- event positions in world millimetres on every event that should show or sound in the world (the current event structs have them);
- unit ids, building ids and race ids that equal the model file names.

## 6. Adding content

### Effects (VFX)

An effect is an id. `EffectSpawner` resolves it as a factory registered in code (`Register`, see `fx/BuiltinEffects.cs`), then as the scene `game/vfx/<id>.tscn`, then as a fallback puff with one warning. To add one: make `vfx/<id>.tscn` (`vfx/dust_puff.tscn` is the worked example) and name it in `fx/event_table.json`. Rules: the root is a `Node3D` at the effect origin, particle nodes are one-shot and not emitting, nothing frees itself, and the root's metadata `lifetime` gives the play time in seconds (otherwise the longest particle lifetime is used). Effects are pooled and capped at 48 playing per id and 320 in total; requests over the cap are dropped, not queued. `shaders/vfx_add.gdshader` and `vfx_soft.gdshader` are starting points for additive and soft particles. The two existing effects, `hit_spark` and `dust_puff`, are examples for the pipeline, not final art.

### Sound (SFX)

`AudioPool` plays what `assets/audio/manifest.json` describes: categories with bus, volume, pitch range, voice limit, cooldown and distances, and sounds with their variation files. Adding or retuning a sound is a manifest change. `Audio.Play(id, position)` returns a handle; `Stop(handle)` is for loops. Implemented from `docs/AUDIO.md` §5: variations without immediate repeat, random pitch and ±1.5 dB volume, voice limit per category, cooldown per sound id, positional playback with inverse-distance attenuation, reduced panning and distance low-pass, the listener above the camera focus, non-positional stereo for the UI, ambience and music categories, loop flags, the buses the manifest names.

Not implemented yet from that list: stealing the oldest voice when a category is full (a full category drops the new sound), category priorities, spreading starts inside a tick, the bus tree with limiter and ducking, ambience cross-fade by camera position, and the rate limits that are game logic. Impact sounds by attacker and target material (`impact_by_material` in the manifest) are also not wired; hits use the generic entries of the event table.

### Event table

`fx/event_table.json` maps an event name to `vfx` and `sfx`, with optional `vfx_scale`, `sfx_volume_db` and `height`. Keys can be narrowed with qualifiers (`damage_dealt:pierce:heavy`); the most specific key wins. An `sfx` of `@unit:attack`, `@unit:death` or `@unit:spawn` plays the sound the manifest lists for that unit, with `sfx_fallback` if it lists none. Changing which effect or sound an event uses is an edit of this file only.

### UI

`ui/UiTheme.cs` builds the one `Theme` (fonts, sizes, colours, panel and bar styles) and `ui/Icon.cs` draws the vector icons; `ui/TopBar.cs` is the example of a HUD panel built on them. The UI is laid out for 1920×1080 and scales with the window (`canvas_items` stretch, `expand` aspect), so panels anchor to edges and never use absolute screen positions. To add a panel: a `Control` class that builds its children in `_Ready`, takes its styles from `UiTheme`, exposes setters like `TopBar` does, and is added to `Ui.Hud` in `UiRoot`. `Ui.HudVisible` hides the whole HUD (F9).

## 7. Known gaps

- Mouse and keyboard paths (edge scroll, middle-mouse drag, zoom to cursor, fullscreen toggle, the F-keys) are implemented but have not been exercised by a person; automated runs cannot take focus. The scripted camera paths are covered by `--shots`.
- The art was built for 2 m grid cells (barracks 4 × 4 m, castle 8 × 8 m); `map.json` now has 2.5 m cells, so a 2 × 2 building has a 5 m footprint and the models stand small in it. The viewer report notes this per building. One of the two has to change.
- Environment models in `assets/models/env/` are not used yet; the dressing is still generated in code.
- `races.json` has only Highmark at the time of writing; the Verdant half is drawn from the client's default race pair.
- Team red in the client is `#d43d3a`, the art bible's preview value is `#d8473f`.
- No settings screen; quality and fullscreen are keys and switches only.
