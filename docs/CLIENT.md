# Client

The Godot project in `game/`: rendering, camera, UI, effects and sound. Everything here works without the simulation: it shows the dressed battlefield, draws and animates units and buildings in all their states, plays effects and sound from an event table, and can check every art asset in the engine. It contains no game rules and has **no reference to the simulation project yet**.

Read `docs/ARCHITECTURE.md` first; this file only adds what is specific to the client.

## 1. Running it

Build with `dotnet build game/LaneWars.csproj` (not the whole solution). After adding asset files run `"$GODOT" --headless --path game --import` once (`tools/env.sh` exports `GODOT`).

Every windowed run from an agent goes through `tools/capture.sh <switches>`: it puts the window off-screen and unfocusable. A person can also just open the project in Godot and press F5.

All switches come after `--` (the capture script adds it). `--help` prints this list.

| Switch | What it does |
|---|---|
| (none) | Sandbox: the battlefield with a small scripted demo battle, demo bases in every building state, sound, and the example HUD. No simulation |
| `--races=<race>,<race>` | Race of player 0 and player 1 (default from `config/client.json`). Each half of the field, its castle, ambience and the music follow it |
| `--shots=<dir>` | Saves the fixed screenshot tour (19 PNGs, §8) and quits |
| `--viewer=<id or path>` | Asset viewer: contact sheets and the contract report for one model, then quits. An id is looked up in `assets/models/{units,buildings,env,projectiles}`; `standin` is the code-built test unit |
| `--viewer=all` | Acceptance run: every model in one launch, one image per asset, summary of all failures and warnings (§3) |
| `--viewer-out=<dir>` | Output folder of `--viewer=all` (default `out/acceptance`) |
| `--audio-check[=<file>]` | Runs the playback checks muted (loops, voice limits, ducking, ambience, rate limits), writes the report (default `out/audio_check.txt`), exit code 1 if one fails |
| `--stress=N[,N…]` | Rendering scale test: N animated units, prints frame times, writes `stress.json` and a screenshot per run, quits. `0` measures the dressed empty battlefield |
| `--renderer=instanced\|nodes\|both` | Unit rendering implementation (default `instanced`; `both` only for `--stress`) |
| `--unit=<unit id>` | Unit model for `--stress` |
| `--duration=<s>` | Measuring time per stress run (default 8) |
| `--out=<dir>` | Output folder of `--viewer=<id>` and `--stress` (default `out/viewer/<id>` and `out/stress` in the repository) |
| `--size=WxH` | Borderless window of exactly this size, e.g. `2560x1440` for measuring |
| `--quality=high\|low` | Quality preset (default high) |
| `--fullscreen` | Start in fullscreen |
| `--empty` | No demo battle or demo buildings |
| `--grid` | Show the build grid (the placement-mode look) |
| `--labels=0\|1` | Placeholder labels |
| `--outline=0\|1\|<px>`, `--rim=<0..1>`, `--tonemap=…` | Look development options, all off by default (see §4) |
| `--mute` | No sound. `--shots`, `--viewer`, `--stress` and `--audio-check` are always muted |
| `--music=0\|1` | Music bed on or off (default on; its level is the Music bus in `config/audio.json`) |
| `--run-seconds=N` | Quit the sandbox after N seconds and print one status line (smoke test) |
| `--stay` | Do not quit after an automated mode |
| `--vsync=0\|1` | Override vertical sync (`--stress` turns it off itself) |
| `--autoplay`, `--seed=N`, `--speed=N` | Reserved for the simulation integration; parsed, not used yet |

Examples:

```sh
tools/capture.sh --shots=D:/git/LaneWars/out/shots/tour
tools/capture.sh --viewer=all --viewer-out=D:/git/LaneWars/out/acceptance
tools/capture.sh --viewer=militia --out=D:/git/LaneWars/out/viewer/militia
tools/capture.sh --audio-check
tools/capture.sh --stress=0,600 --renderer=instanced --size=2560x1440 --unit=militia
tools/capture.sh --races=verdant,highmark --run-seconds=8 --mute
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
│  ├─ Audio           sound playback: voices, buses, ducking     fx/AudioPool.cs
│  └─ AudioDirector   wind, race ambience, music                 fx/AudioDirector.cs
├─ Ui (CanvasLayer)   theme, HUD root, example top bar           ui/UiRoot.cs
└─ Mode               Sandbox / Shots / Viewer / Acceptance / Stress / AudioCheck
```

| Folder | Contents |
|---|---|
| `app/` | Boot (`Main`), command line, input map, quality presets, screenshot helper, `ClientConfig` |
| `config/` | The client's own data: `client.json` (team colours, glow, default races), `themes.json` (one theme per race), `audio.json` (playback rules) |
| `world/` | Battlefield layout from data, ground, dressing, race themes, placeholders, lighting, palette |
| `camera/` | The strategy camera rig |
| `render/` | Model loading, sidecar reader, team colours, the unit renderer interface and its two implementations, the bake step, the building view, the stand-in unit |
| `fx/` | Event table and presenter, effect pool, audio pool, audio settings, audio director, construction sounds, `event_table.json` |
| `ui/` | Theme, vector icons, HUD root, the example top bar |
| `modes/` | What the program does after boot: sandbox, shots, viewer, acceptance, stress, audio check; `AssetReport` (the contract checks) |
| `shaders/` | Ground, props, team colour, instanced units, two effect shaders, the optional outline pass |
| `vfx/` | Effect scenes, one file per effect id |
| `assets/fonts/` | Cinzel (headings) and Alegreya Sans (text), both under the SIL Open Font License, licence text next to each |

`Main.Instance` gives access to the long-lived parts: `Look`, `Battlefield`, `Rig`, `Effects`, `Audio`, `AudioDirector`, `Presenter`, `Ui`, `Quality`, `Args`. `Main.Quit()` is the one way out: it clears the caches so Godot exits without leak messages.

### Data the client owns

Game rules stay in `game/data/`. What only concerns how the game looks and sounds is in `game/config/`, read through `app/ClientConfig.cs`; each file explains its keys in an `_about` entry.

| File | Holds |
|---|---|
| `config/client.json` | **The team colours** (blue `#3f6fd8`, red `#d8473f` as in the art bible, neutral) – the one place they are defined; `Palette` and `TeamColors` read them. Glow energy per asset folder (units and buildings 2.2, environment 1.25, projectiles 2.2) and per id (`holy_bolt` 2.6, `sap_well` and its sapling 1.5). The default race pair |
| `config/themes.json` | One theme per race: ground colours, construction and ruin model names, debris pieces, whether buildings have a sapling stage, ambience and music ids, and the dressing recipe. Plus the neutral midline landmark |
| `config/audio.json` | Bus tree and volumes, limiter, voice counts, priorities, start spread, ducking, rate limits, ambience cross-fade, music, construction sound mode |

### Axes

Simulation X is world X and simulation Y is world Z; one metre is one unit; millimetres divide by 1000 and nothing else. Player 0 is at low X, which is the left of the screen. The camera stands at +Z and looks towards −Z, so the **far edge** of the field is at low Z and the **near edge** at high Z. Models face +Z. A yaw of 0 faces +Z and positive yaw turns towards +X, so a unit of player 0 marching at the enemy has yaw +π/2 (`Facing.March`, `Facing.Yaw`).

### Battlefield layout

`BattlefieldLayout.FromData()` reads `game/data/map.json` (cell size, zone columns and rows, lane length, lane half-width, castle cell) and the footprints in `game/data/buildings.json`, with the same geometry rules as the simulation's `MapDef`: player 0's build zone starts at X = 0, the lane lies between the zones, and a player's grid columns are counted from that player's own back edge. With the current data the field is 140 × 24 m: two 36 × 24 m build zones (18 × 12 cells of 2 m) and a 68 m lane whose marching path is 12 m wide. A castle takes 4 × 4 cells, every other building 2 × 2, which is the size the art was built for. Ground shader, dressing, camera limits, grid and castle positions are all derived from this object, so a change in `map.json` needs no code change. `Provisional()` is only the fallback when the file is missing.

### Race themes and dressing

Either player can be either race. `Main` takes the race pair from `--races` or `config/client.json`, and everything on a half follows the race playing there: ground colours, dressing, castle, ambience bed. `world/RaceTheme.cs` is the reader; a new race is a new entry in `config/themes.json`.

`world/Dressing.cs` scatters the environment kit (`assets/models/env/`) from the theme's recipe. The scatter is seeded, so it is the same on every run and machine. Every model is drawn as one `MultiMesh` per mesh part, so the whole dressing costs a fixed number of draw calls however many props there are. The layers:

| Layer | Where | What |
|---|---|---|
| `tufts` | The whole field and a margin | Grass tufts at 0.11 per m², lane and yards included; they sway in the wind and cast no shadow. Tufts under a building are hidden (`Dressing.SetGroundCleared`) |
| `lane_row` | Both sides of the lane, 1.3–1.8 m outside the marching path | Lane stones, marking the path |
| `far` | 1.5–7 m beyond the far edge | Tall props allowed. Highmark: cottage with well, barrels and crates, wheat patches behind a fence with hay bales, signpost, a row of trees. Verdant: twisted trees, giant mushrooms, glow bulbs, root arches, hanging vines |
| `near` | 0.8–3.5 m beyond the near edge | Low props only: bushes, flowers, ferns, stones, for Highmark a field wall with corner pieces. The clumps carry `max_height: 1.0`, which scales down anything taller |
| `behind` | Beyond each base's back edge | Trees and rocks behind the castle |
| `backdrop` | Outside the bands, to 60 m | Forest that thickens with distance. On the near edge the undergrowth starts at 9 m but trees only at 12.5 m (`trees_start_near`), so no tree crown stands in the foreground when the camera is zoomed in on that edge |
| midline | On the far edge where the halves meet | The `ruined_watchtower` with rocks around it |

The lane and the build zones stay clean: every prop is pushed outside the playable rectangle by its own radius. Layer types (`row`, `clumps`, `group`, `wall`) and their keys are explained at the top of `themes.json`. The low quality preset draws 45 % of the scatter (`Dressing.SetDensity`); fixed arrangements are never thinned.

`grain_cart` is in the env folder but is not dressing: its sidecar describes it as the cart of the bread chain that walks a path, so it waits for the match view.

## 3. Models

`render/ModelLibrary.cs` loads `assets/models/<kind>/<id>.glb`, imported or straight from the file. At load it does three things the asset contract asks of the client:

- turns on vertex colour as albedo for every material whose mesh has colours. Godot's glTF importer leaves this off, so in the Godot editor the models look white; in the game they are correct;
- sets looping from the sidecar `<id>.meta.json` (`render/ModelMeta.cs`), with the names `idle`, `walk`, `work` as fallback for a model without one;
- sets the emission energy of materials named `Glow` from `config/client.json` (`ModelLibrary.GlowEnergyFor`).

`render/TeamColors.cs` replaces every surface whose material is named `TeamColor` with one shared material per side (`shaders/team_color.gdshader`): team colour × vertex colour.

`ModelMeta` exposes what the sidecar holds: bounds, footprint, the attach points (`overhead`, `hit`, `projectile_origin`, `spawn`, `cast`), clip lengths with `hit_seconds` and `stride_m`, the budget exception if one is declared, the building state (`construction`, `ruin`), the sapling or mature partner, and the bones that show a stored amount.

### Building view

`render/BuildingView.cs` shows one building in whatever state it is in. It has no rules; it is driven by a small value:

```
BuildingViewState(Stage, Progress = 1, Working = true, Stored = -1)
Stage: Construction | Sapling | Complete | Ruin
```

| Call | Effect |
|---|---|
| `BuildingView.Create(buildingId, race, team, cells, cellSize)` | A node to add to the scene and place at the footprint centre |
| `Apply(state, instant)` | Shows the stage. `instant` skips the transition (use it when a match is loaded) |
| `Overhead`, `OverheadLocal` | Health bar anchor, from the sidecar point `overhead` of the model shown now |
| `SpawnPoint` | The sidecar point `spawn` |
| `SetTeam`, `Footprint`, `State`, `ModelId`, `IsPlaceholder` | As named |

What each stage shows:

- **Construction**: the site model of the race and footprint (`construction_<race>_<n>x<n>` from the theme), with its `build` clip held at `Progress` (0–1) and never playing on its own. While a site is shown it scatters the manifest's construction sounds (`fx/ConstructionSounds.cs`; set `ConstructionAudible = false` to silence one).
- **Sapling**: for races whose theme says `matures` – the `<id>_sapling` model. Other races go straight to Complete.
- **Complete**: the building. `Working` plays or pauses its `work` loop. `Stored` shows that many of the store bones (the quarry's stones) by bone scale; −1 leaves them to the animation.
- **Ruin**: the ruin model of the race and footprint, and at the moment of collapse a burst of debris pieces (the theme's `debris` models; 12 for a 2 × 2 building, 20 for a castle) thrown out on short arcs.

A change of stage swaps the model with a short pop (0.34 s squash and overshoot). A building without a model is a grey box with a team-coloured roof and a "placeholder" label (`world/Placeholders.cs`); when a model with the right id appears it replaces the box without a code change.

`modes/DemoContent.cs` builds the demo bases through this class, including a half-built site, a ruin, one building cycling through all stages, and a quarry counting its stones.

### Asset viewer and acceptance run

`--viewer=<id>` writes contact sheets for one model: `01_turntable.png` (eight views; the 0° tile must show the front), `02_teams.png`, `03_game_camera.png` (four zoom distances at real game size), `04_animations.png`, `05_instanced.png` (both unit renderers side by side) and `report.txt`.

`--viewer=all` is the acceptance run over every model (about 70 s for 99 models). It writes into `out/acceptance` or `--viewer-out`:

| File | Shows |
|---|---|
| `summary.txt` | Counts, then every `[FAIL]` and `[warn]` by asset, then the list of clean assets |
| `reports.txt` | The full contract report of every asset |
| `assets/<folder>/<id>.png` | One tile per asset from a game-like angle: blue on the left and red on the right when it has team colour, and an inset at the default game zoom in real pixels. For units the blue copy is drawn by the node renderer and the red copy by the instanced renderer |
| `assets/units/<id>_clips.png` | One row per clip, five moments, node renderer and instanced renderer side by side. For attacks the moments straddle `hit_seconds` |
| `assets/units/<id>_hit.png` | The attack just before and just after the hit, large – where a projectile or hidden part must appear or vanish |
| `assets/buildings/<id>_clips.png` | `work` in five phases; `build` held at 0, 25, 50, 75, 100 % through `BuildingView`; store bones at 0, 1, 2, n−2, n |
| `pages/*.png` | The tiles and clip rows collected into pages, plus `growth.png` (sapling next to mature for every pair) and `transitions.png` (each stage change photographed over 1.6 s) |

The contract checks (`modes/AssetReport.cs`): at most four materials, named `Palette`, `TeamColor` or `Glow`; vertex colours on every surface; `Glow` has emission; sidecar present and its triangle, bone and material counts equal the file; budget (a `budget` entry in the sidecar is accepted and noted); clips equal the sidecar's list and lengths. Units: one armature, `TeamColor`, the four required clips, origin at the feet, `overhead` and `hit` or `projectile_origin`, `hit_seconds`, `stride_m`, and the instanced bake kept every clip and the team colour. Buildings: `TeamColor`, origin on the ground and in the middle of the footprint, fits the footprint from the game data, `overhead`, a non-looping `build` clip on construction sites, sapling and mature partners with the same footprint and spawn point. Environment models touch the ground; projectiles are small.

The checks decide `[ok]`, `[note]`, `[warn]` or `[FAIL]`; whether an asset *looks* right is judged on the images.

## 4. Rendering

Forward+ renderer. Presets are in `app/Quality.cs`; a preset is a record, so adding a setting is one field, two values and one line in `Apply`.

| | High (default) | Low (F6 or `--quality=low`) |
|---|---|---|
| Anti-aliasing | MSAA 4× | FXAA |
| Shadows | 4096, soft filter | 2048, cheaper filter |
| SSAO | on | off |
| Glow | on | off |
| Dressing density | 100 % | 45 % |

The look (`world/Look.cs`): one warm sun and cool sky ambient, Filmic tonemapping, mild depth fog that only touches the far background, debanding on. The sun uses a single orthogonal shadow split that the camera rig refits every frame to exactly what is on screen, and the camera keeps tight near and far planes; together these keep shadows sharp at any zoom and avoid depth fighting. The ground is one plane with a procedural shader (`shaders/ground.gdshader`): lane dirt, the two yards and grass, with each half in the colours of its race's theme, blended at the middle. The build grid and the placement preview are part of that shader and only visible when switched on (`Battlefield.SetGridVisible`, `SetPlacementPreview`).

**Outline and rim light were evaluated and are off.** A screen-space depth outline (`shaders/outline_post.gdshader`, `--outline=1`) and a rim light on units (`--rim=0.5`) were compared against the plain image in the tour shots and in 1:1 crops at four zoom distances. At a thin line the difference is hardly visible at game size; at a thick line the units get a pale halo and props are outlined too. Units already separate from the ground through team colour, shadow and SSAO. Both remain as options in case later art changes the picture.

### Camera

`camera/StrategyCamera.cs`. Field of view 34°, pitch 44° when close rising to 58° when far, zoom from 16 m to the distance at which the whole field fits the window width, default 62 m. Movement and zoom are smoothed; the focus is clamped to the field and the clamp tightens as the camera zooms out. `Snap`, `MoveTo` (tweened, used for scripted shots) and `JumpTo` take a `CameraShot`. The audio listener sits above the point the camera looks at, not at the camera.

### Unit rendering: two implementations, measured

All unit drawing goes through `render/IUnitRenderer.cs`: `Spawn`, `SetTransform`, `Play(animation, speed)`, `SetTeam`, `Flash`, `SetOpacity`, `Remove`. Handles are ints. The instanced renderer can also hold a clip at a given time (`SetAnimationTime`), which the acceptance run uses.

- **`NodeUnitRenderer`**: one instance of the model scene per unit, each with its own `Skeleton3D` and `AnimationPlayer`. Simple, and the reference for correctness.
- **`InstancedUnitRenderer`**: one `MultiMesh` per unit type. At first use a unit type is baked (`render/UnitBaker.cs`, 10–100 ms): all meshes merged into one, materials flattened into per-vertex values (team colour and glow kept as flags), and every animation sampled at 30 frames per second into a texture of bone matrices. The vertex shader (`shaders/unit_instanced.gdshader`) skins from that texture. Per unit the CPU only writes 20 floats per frame: transform, team colour and opacity, and the animation row with a blend to the previous pose. One draw call per unit type and per shadow pass, regardless of count. Death fade is a dither, so units stay in the opaque pass.

Because the bake stores full bone matrices, animation by bone scale survives it: parts hidden at scale 0.001 (the longbowman's arrow, the trebuchet's stone, the oracle's orb) and the pulsing lantern and sap hearts look the same in both renderers. The acceptance run compares the two for every clip of every unit. All ten units, including the knight (25 bones), the elder walker (23 bones) and the legless bloom oracle, go through the instanced path.

Measured with `--stress`, 2560×1440 borderless, vsync off, HUD visible, the camera at the overview so the whole dressed field is on screen. Machine: i7-12700K, RTX 3080, while other work kept the CPU busy, so the 1 % lows are noisy.

With the environment kit as dressing (stage 1b):

| Scene | High preset | Low preset |
|---|---|---|
| Dressed empty field | 2.90 ms (345 fps), 1 % low 263 fps, 217 draw calls, 247 k triangles | 1.32 ms (758 fps), 1 % low 339 fps |
| + 600 instanced units | 3.48 ms (288 fps), 1 % low 210 fps, 219 draw calls | 1.73 ms (580 fps), 1 % low 367 fps |

The high-preset run used `bloom_oracle`, the low-preset run `militia`. 600 units add about 0.5 ms and two draw calls.

Renderer comparison from stage 1 (code-generated dressing, hero unit `militia`, 1,036 triangles, 16 bones):

| Units | Instanced avg | Instanced 1 % low | Nodes avg | Nodes 1 % low |
|---|---|---|---|---|
| 0 (empty field) | 3.83 ms (261 fps) | 135 fps | – | – |
| 300 | 4.28 ms (234 fps) | 125 fps | 7.68 ms (130 fps) | 74 fps |
| 600 | 4.12 ms (243 fps) | 122 fps | 13.46 ms (74 fps) | 52 fps |
| 1000 | 4.66 ms (215 fps) | 127 fps | 22.44 ms (45 fps) | 34 fps |

**Decision: the instanced renderer is the default.** Its cost barely grows with count, while the node renderer misses the 60 fps target at 600 units in its 1 % lows and by average at 1000. The node renderer stays for the viewer comparison and as a fallback (`--renderer=nodes`).

Limits of the instanced renderer, by design: animations are sampled, so nothing can be attached to a bone at runtime (effects use the sidecar points instead); a unit is one merged mesh, so per-part hiding is only what the animation itself does; a new unit type adds a bake of 10–100 ms at its first spawn (pre-bake all types of both races at match load). `Flash` is implemented only in the instanced renderer.

## 5. Sound

Three parts: `fx/AudioPool.cs` plays single sounds under the rules of `docs/AUDIO.md` §5, `fx/AudioDirector.cs` runs the beds, `fx/EventPresenter.cs` turns game events into sounds and effects. The sound list is the audio designer's `assets/audio/manifest.json`; the playback rules are data in `config/audio.json`.

### Playing a sound

`Audio.Play(soundId, position, volumeDb, pitchScale, delaySeconds, source)` returns a handle, or 0 when the sound was not started. In order:

1. **Rate limits.** A sound id inside its cooldown, or inside a rate limit from `config/audio.json` (counted per `source` where the rule says so), is merged into the one already playing.
2. **Range.** A positional sound beyond its category's maximum distance from the listener is not started.
3. **Category full.** If the new sound would be quieter at the listener than everything playing in its category it is dropped; otherwise it takes the oldest voice of the category.
4. **Pool full** (32 positional voices, 12 stereo). It takes the voice of the least important category below its own in the `priority` list, or of an equally important but quieter sound; if there is none it is dropped.
5. **Start.** A variation that is not the last one played, random pitch and ±1.5 dB, and for positional one-shots a random delay of 0–45 ms so that many events of one tick do not start on the same sample.

The pool counts `Played`, `Dropped`, `Stolen`, `Merged` and `OutOfRange`; the sandbox prints them on exit.

**Buses** are built in code from `config/audio.json`: `Combat`, `Units`, `Abilities`, `Heavy`, `Buildings`, `Economy` → `SFX` → `Master`; `UI`, `Ambience`, `Music` → `Master`. `Master` carries a hard limiter at −1 dB. **Ducking**: while a sound of the categories `stinger` or `castle` plays, `Music` and `Ambience` drop by 3.5 dB (80 ms down, 700 ms back).

**Loops.** The seven loop files (three ambience beds, two construction loops, two music beds) import with their loop points and were verified to keep playing across the loop point (`--audio-check`). If an imported loop ever reports no loop mode, the pool loops the whole file and says so in the log.

### Beds

`AudioDirector` keeps the wind bed on at all times. Each race's ambience bed (from its theme) fades in as the camera focus moves towards that race's base (from 30 % to 80 % of the way from the middle) and is silent in the overview, so the middle of the lane has wind only. The music bed of player 0's race plays on the `Music` bus, which is set to −10 dB: the beds are placeholders according to the audio designer, so they are wired but kept low. `--music=0` or `SetMusicEnabled(false)` turns them off; `SetMusicRace` switches with a fade.

### Events

`fx/event_table.json` maps an event name to `vfx` and `sfx`, with optional `vfx_scale`, `sfx_volume_db` and `height`. Keys can be narrowed with qualifiers (`damage_dealt:pierce:heavy`, `round_ended:won`); the most specific key wins. An `sfx` entry is a sound id, a list of them, or a reference that is looked up in the manifest:

| Reference | Resolves to |
|---|---|
| `@unit:spawn`, `@unit:attack`, `@unit:death` | That unit's sound for the role |
| `@ability` | The unit's sound for the ability named in the qualifier |
| `@impact` | The impact sound for this attacker against this target's material (`impact_by_material` in the manifest; a unit's own `impact` wins) |
| `@building:place`, `:complete`, `:mature`, `:destroyed`, `:hit`, `:alarm` | That building's sound for the role |

`sfx_fallback` plays when the manifest has no entry. The full call is `Presenter.Raise(eventName, position, qualifier1, qualifier2, yaw, attacker, target, source)`: `attacker` and `target` are unit or building ids (for `@impact`), `source` names the individual emitter for per-source rate limits, e.g. `"castle0"`. The event names and qualifiers the table expects are listed at its top.

Rate limits that are game logic are data in `config/audio.json` (`rate_limits`): a castle's alarm at most once per 12 s per castle, castle hit sounds at most every 500 ms per castle, the treant's regeneration sound every 4 s per unit, the gold tick every 800 ms. `timing` holds the two special cases from the audio notes: the elder walker's attack sound starts at the hit (delayed by the clip's `hit_seconds`), and the knight's charge impact has a lead time (see §9).

### Adding a sound

A new or retuned sound is a manifest change (audio designer). Which event plays it is an edit of `fx/event_table.json`. A new playback rule is an edit of `config/audio.json`. `--audio-check` then verifies loops, limits, ducking, beds and the impact table without making a sound.

## 6. How the simulation plugs in

Not done yet. The intended shape is one new node, a match view under `World`, that replaces `DemoContent` (which is the model for it: it drives the same renderer, building view and presenter calls from a fake battle).

1. Add the project reference to `LaneWars.Sim` in `game/LaneWars.csproj`. Create the `Match` from `game/data` and step it from a fixed-step accumulator in `_Process`. Pass the races of the two players to `Main` the way `--races` does.
2. Units: on `UnitSpawned` call `IUnitRenderer.Spawn(unitId, TeamColors.OfPlayer(player), position, yaw)` and keep the handle by simulation unit id. Every frame call `SetTransform` with the position interpolated between the last two ticks. On state changes call `Play`: `walk` with speed `move_speed / (stride_m / walk_seconds)`, `attack` with speed `attack_seconds / attack_period`, `death` once; then fade with `SetOpacity` and `Remove`. Stride, clip lengths and hit time come from `ModelMeta`.
3. Buildings and castles: `BuildingView.Create(id, race, team, cells, layout.CellSize)` at `layout.FootprintCentreWorld(player, cell.X, cell.Y, w, h)`, then `Apply` a `BuildingViewState` whenever stage, construction progress, working state or stored amount changes. Call `Battlefield.Dressing.SetGroundCleared` for the footprint so no grass stands inside the building. The health bar goes at `Overhead`. Projectiles: `ModelLibrary.Instantiate(ModelKind.Projectile, id, team)`, flying from the attacker's `projectile_origin` to the target's `hit` point.
4. Events: for every event of a tick call `Presenter.Raise(...)` with position, qualifiers, and for hits the attacker and target ids; for castle damage the `source`.
5. HUD: push numbers into `Ui.TopBar` (`SetGold`, `SetTickProgress`, `SetSpecial`, `SetCastle`, `SetScore`, `SetMatchTime`).
6. Placement: `Battlefield.SetGridVisible(player, true)`, `SetPlacementPreview(layout.FootprintRect(...), colour)`; turn a mouse position into a cell with the simulation's `MapDef.WorldToFootprintCell`.
7. `--autoplay`, `--seed`, `--speed` are already parsed (`Main.Instance.Args`).

What the client needs from the simulation for this:

- per unit and tick: id, unit type id, player, position, and enough state to choose an animation (moving, attacking with the attack's period, dead). A facing or the current target position, otherwise the client derives yaw from movement;
- the position of the previous tick, or a stable id so the client can keep it, for interpolation;
- per building: id, player, cell, footprint, stage (under construction with progress, sapling, complete, destroyed), whether it is working, and the stored amount where it has one;
- event positions in world millimetres on every event that should show or sound in the world, and on damage events the ids of attacker and target;
- unit ids, building ids and race ids that equal the model file names and the manifest keys.

## 7. Adding content

### Effects (VFX)

An effect is an id. `EffectSpawner` resolves it as a factory registered in code (`Register`, see `fx/BuiltinEffects.cs`), then as the scene `game/vfx/<id>.tscn`, then as a fallback puff with one warning. To add one: make `vfx/<id>.tscn` (`vfx/dust_puff.tscn` is the worked example) and name it in `fx/event_table.json`. Rules: the root is a `Node3D` at the effect origin, particle nodes are one-shot and not emitting, nothing frees itself, and the root's metadata `lifetime` gives the play time in seconds (otherwise the longest particle lifetime is used). Effects are pooled and capped at 48 playing per id and 320 in total; requests over the cap are dropped, not queued. `shaders/vfx_add.gdshader` and `vfx_soft.gdshader` are starting points for additive and soft particles. The two existing effects, `hit_spark` and `dust_puff`, are examples for the pipeline, not final art.

### Models

Put `<id>.glb` and `<id>.meta.json` in the right folder under `assets/models/`, run the import, then `tools/capture.sh --viewer=<id>` for one model or `--viewer=all` for everything. A building needs no client change; its construction site and ruin are picked by race and footprint. An environment model appears on the field once a recipe in `config/themes.json` names it.

### UI

`ui/UiTheme.cs` builds the one `Theme` (fonts, sizes, colours, panel and bar styles) and `ui/Icon.cs` draws the vector icons; `ui/TopBar.cs` is the example of a HUD panel built on them. The UI is laid out for 1920×1080 and scales with the window (`canvas_items` stretch, `expand` aspect), so panels anchor to edges and never use absolute screen positions. To add a panel: a `Control` class that builds its children in `_Ready`, takes its styles from `UiTheme`, exposes setters like `TopBar` does, and is added to `Ui.Hud` in `UiRoot`. `Ui.HudVisible` hides the whole HUD (F9).

## 8. The screenshot tour

`--shots=<dir>` saves these 19 pictures at 1920×1080 with the demo content. Look at them after any change to the look.

| Shot | Shows |
|---|---|
| `01_overview` | The whole field at the farthest zoom |
| `02_default_hud` | Default zoom with the HUD |
| `03_base_p0`, `04_base_p1` | Each base |
| `05_lane_centre` | The middle of the lane with the demo battle |
| `06_closeup_castle`, `07_closeup_battle` | Closest zoom |
| `08_placement_grid` | The build grid and a placement preview |
| `09_low_quality` | The low preset |
| `10_cinematic` | A low angle, for the look only |
| `11_building_states_p0`, `12_building_states_p1` | Each base's buildings in their states, with a green bar at every `Overhead` anchor |
| `13_far_edge_p0`, `14_far_edge_p1` | The far-edge dressing of each half |
| `15_near_edge_p0`, `16_near_edge_p1` | The near-edge dressing of each half (low props only) |
| `17_midline_landmark` | The watchtower where the halves meet |
| `18_behind_castle_p0`, `19_behind_castle_p1` | Behind each castle |

## 9. Known gaps

- Mouse and keyboard paths (edge scroll, middle-mouse drag, zoom to cursor, fullscreen toggle, the F-keys) are implemented but have not been exercised by a person; automated runs cannot take focus. The scripted camera paths are covered by `--shots`. For the same reason no sound has been listened to from the client: checks run muted and verify playback state, not how it sounds.
- `game/data/buildings.json` and `races.json` hold only Highmark at the time of writing. The Verdant half comes from the client's default race pair; Verdant building footprints are taken from the model sidecars until the data has them.
- The random start spread of sounds is quantised to rendered frames (about 7 ms at 144 fps, 17 ms at 60 fps), because voices are started from `_Process`.
- The knight's charge impact should start 100 ms before the hit. The value and the delay mechanism exist, but a sound cannot start before the event that asks for it; this needs the simulation to announce the charge hit early, or the match view to predict it.
- When a construction loop loses its voice to a nearer site it is asked for again every 1.5 s; with the default mode (`oneshots`) this does not occur.
- The music beds are placeholders and play at −10 dB.
- `grain_cart` (the bread chain's cart) is not shown anywhere yet; it needs the match view.
- No settings screen; quality, music and fullscreen are keys and switches only.
