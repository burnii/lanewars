# Client

The Godot project in `game/`: it runs the match from `src/LaneWars.Sim`, shows it, takes the player's orders and plays effects and sound. It contains no game rules: everything a unit or building does is decided by the simulation and read by the client from its state and events.

Read `docs/ARCHITECTURE.md` and `docs/SIM_API.md` first; this file only adds what is specific to the client.

## 1. Running it

### To play

Double-click **`play.bat`** in the repository root, or run `tools/play.sh` from Git Bash. Both build the C# project, then start the game in a normal, focused window with sound. Arguments are passed on: `play.bat --fullscreen`, `play.bat --autoplay` (watch AI against AI), `play.bat --help`.

Without the scripts: `dotnet build game/LaneWars.csproj`, then `D:/Godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64.exe --path game`. Opening the project in the Godot editor and pressing F5 works as well.

A normal start has no console window. What the game prints goes to `%APPDATA%\Godot\app_userdata\Lane Wars\logs\godot.log` (the last few runs are kept there); F12 screenshots go to the same `Lane Wars` folder. `tools/play.sh` uses the console build of Godot and prints into the terminal.

### How to play

On the start screen choose your people, the enemy's and the enemy's skill, then start. You are the blue side on the left. A match is best of three rounds; a round is won by destroying the enemy castle (or, when the round timer runs out, by having the healthier castle).

You only build. Every military building trains its unit again and again; the units walk down the lane and fight on their own. Economy buildings raise the gold you receive at every income tick. Some buildings need another one nearby (Farm → Mill → Bakery; the game draws the range and the links while you place them), and a working Bakery makes military buildings inside its ring train faster.

| Do this | With |
|---|---|
| Take a building in hand | Click it in the build menu, or press its number key (`1`–`9`, `0`; shown on the button) |
| Place it | Left click on a free place in your yard (green outline). Amber = you cannot pay for it yet, red = it cannot stand there |
| Place several of the same | Hold Shift while clicking |
| Put it back | Right click or Esc (or click its button again) |
| See what a building does and costs | Rest the mouse on its button |
| Select a building, buy its upgrades | Left click the building; the panel at the bottom left lists upgrades. Right click or Esc deselects |
| Move the camera | W A S D or the arrow keys, or push the mouse against a screen edge; middle mouse button drags the ground |
| Zoom | Mouse wheel (towards the cursor), Page Up / Page Down |
| Jump to your base / the enemy base / the middle | Home / End / Space |
| Pause | P, or the `II` button |
| Game speed | `,` slower and `.` faster, or the `1x` `2x` `4x` buttons |
| Pause menu (resume, restart, back to start, quit, damage numbers, music) | Esc with nothing in hand, or the Menu button |
| Damage numbers on / off | N |
| Fullscreen | F11 or Alt+Enter |
| Screenshot (to the user data folder) | F12 |
| Quality high / low, edge scrolling, HUD, placeholder labels | F6, F8, F9, F3 |

The input map is built in `app/InputSetup.cs`; the build hotkeys are `build_hotkeys` in `config/client.json`.

### For checks and development

Build with `dotnet build game/LaneWars.csproj` (not the whole solution). After adding asset files run `"$GODOT" --headless --path game --import` once (`tools/env.sh` exports `GODOT`).

Every windowed run from an agent goes through `tools/capture.sh <switches>`: it puts the window off-screen and unfocusable and adds `--mute`. Runs that need no picture use `"$GODOT" --headless --path game -- <switches>`; without a sound device nothing is played.

All switches come after `--` (both scripts add it). `--help` prints this list.

| Switch | What it does |
|---|---|
| (none) | The game: start screen, then a match against the AI |
| `--start` | Skip the start screen: you play the first race of `--races` against the second AI level of `--ai` |
| `--races=<race>,<race>` | Race of player 0 and player 1 (default from `config/client.json`). Each half of the field, its castle, ambience and the music follow it |
| `--ai=<level>,<level>` | AI level per side from `data/ai.json` (default `medium,medium`) |
| `--autoplay` | AI against AI in the real client. Quits after the match unless `--stay` |
| `--seed=N` | Match seed. Default 1 in automated runs, taken from the clock otherwise |
| `--speed=N` | Game speed at the start (1 = normal). Above 4.5 effects, sounds and numbers are skipped |
| `--rounds=N` | Quit an automated run after N rounds instead of after the match |
| `--verify=0\|1` | At every round end, replay the match without a view and compare the state hash (§8). On by default in automated runs |
| `--shots=<dir>` | The match tour (§9): plays an AI-against-AI match and saves 28 pictures at set moments, then quits. `--duration=<s>` caps the real time (default 600) |
| `--playtest-bot` | The scripted player (§8): clicks through the start screen and plays through the mouse and key path. `--out=<dir>` saves four pictures, `--speed` applies after its checks, `--duration=<s>` caps the real time (default 900) |
| `--bench[=<game seconds>]` | Autoplay fast to that round time (default 480), then measure frame times at normal speed from three camera positions and quit. `--duration=<s>` per position (default 8) |
| `--data=<dir>` | Read the game data from another folder (tests with changed data) |
| `--sandbox` | The stage-1 demo scene without a match: static armies and bases in every building state, free camera. With `--shots=<dir>` it saves the static scene tour (§9); `--run-seconds=N` quits after N seconds; `--empty` leaves out the demo content |
| `--viewer=<id or path>` | Asset viewer: contact sheets and the contract report for one model, then quits. An id is looked up in `assets/models/{units,buildings,env,projectiles}`; `standin` is the code-built test unit |
| `--viewer=all` | Acceptance run: every model in one launch, one image per asset, summary of all failures and warnings (§3) |
| `--viewer-out=<dir>` | Output folder of `--viewer=all` (default `out/acceptance`) |
| `--audio-check[=<file>]` | Runs the playback checks muted (loops, voice limits, ducking, ambience, rate limits), writes the report (default `out/audio_check.txt`), exit code 1 if one fails |
| `--stress=N[,N…]` | Rendering scale test: N animated units, prints frame times, writes `stress.json` and a screenshot per run, quits. `0` measures the dressed empty battlefield |
| `--renderer=instanced\|nodes\|both` | Unit rendering implementation for the sandbox and `--stress` (default `instanced`; `both` only for `--stress`). A match always uses the instanced renderer |
| `--unit=<unit id>` | Unit model for `--stress` |
| `--out=<dir>` | Output folder of `--viewer=<id>`, `--stress`, `--playtest-bot` and `--bench` pictures |
| `--size=WxH` | Borderless window of exactly this size, e.g. `2560x1440` for measuring |
| `--quality=high\|low` | Quality preset (default high) |
| `--fullscreen` | Start in fullscreen |
| `--grid` | Show the build grid from the start (look development) |
| `--labels=0\|1` | Placeholder labels |
| `--outline=0\|1\|<px>`, `--rim=<0..1>`, `--tonemap=…` | Look development options, all off by default (see §4) |
| `--mute` | No sound. `--shots`, `--viewer`, `--stress`, `--audio-check`, `--playtest-bot` and `--bench` are always muted |
| `--music=0\|1` | Music bed on or off (default on; its level is the Music bus in `config/audio.json`) |
| `--stay` | Do not quit after an automated mode |
| `--vsync=0\|1` | Override vertical sync (`--stress` and `--bench` turn it off themselves) |

Examples:

```sh
tools/play.sh                                                     # play
tools/capture.sh --shots=D:/git/LaneWars/out/shots/match --seed=3  # match tour
tools/capture.sh --playtest-bot --rounds=1 --speed=8 --size=2560x1440 --out=D:/git/LaneWars/out/shots/bot
tools/capture.sh --bench=480 --size=2560x1440
"$GODOT" --headless --path game -- --autoplay --speed=40 --seed=7 --races=verdant,highmark
tools/capture.sh --sandbox --shots=D:/git/LaneWars/out/shots/tour
tools/capture.sh --viewer=all --viewer-out=D:/git/LaneWars/out/acceptance
tools/capture.sh --audio-check
```

## 2. Structure

Everything is built in C#. The only scene file besides the example effect is `Main.tscn`, which is one node with `app/Main.cs` attached. To change something, edit the class that builds it. The namespace `LaneWars.Game` (folder `match/`) is the only code that uses simulation types besides `GameMode`, the HUD panels that read them, and the three scripted checks.

```
Main (app/Main.cs)
├─ World
│  ├─ Look            environment, sun, post-processing          world/Look.cs
│  ├─ Battlefield     ground, dressing, scenery castles, grid    world/Battlefield.cs
│  ├─ StrategyCamera  camera rig and audio listener              camera/StrategyCamera.cs
│  ├─ Effects         pooled world-space effects                 fx/EffectSpawner.cs
│  └─ MatchView       units, buildings, projectiles, bars, carts match/MatchView*.cs   (one per match)
├─ Services
│  ├─ Audio           sound playback: voices, buses, ducking     fx/AudioPool.cs
│  └─ AudioDirector   wind, race ambience, music                 fx/AudioDirector.cs
├─ Ui (CanvasLayer)   theme, HUD root, top bar                   ui/UiRoot.cs
│  └─ Hud             floating numbers, top bar, MatchHud (build menu, info panel, hover card,
│                     message line, banner, speed buttons), start screen, pause menu, end screen
└─ Mode               GameMode (default) | Sandbox | Shots | Viewer | Acceptance | Stress | AudioCheck
   └─ (GameMode)      MatchRunner, PlacementController, and one of MatchTour / PlaytestBot / MatchBench
```

| Folder | Contents |
|---|---|
| `app/` | Boot (`Main`), command line, input map, quality presets, screenshot helper, `ClientConfig` |
| `config/` | The client's own data: `client.json` (team colours, glow, default races, game speeds, build hotkeys, damage numbers), `themes.json` (one theme per race), `audio.json` (playback rules), `text.json` (every text of the UI) |
| `match/` | Everything that touches the simulation: `MatchRunner` (stepping, orders, replay check), `MatchView` (shows the state and events), `PlacementController` (the player's orders), `WorldBars`, `FloatingNumbers`, `GroundMarks` |
| `world/` | Battlefield layout from data, ground, dressing, race themes, placeholders, lighting, palette |
| `camera/` | The strategy camera rig |
| `render/` | Model loading, sidecar reader, team colours, the unit renderer interface and its two implementations, the bake step, the building view, the stand-in unit |
| `fx/` | Event table and presenter, effect pool, audio pool, audio settings, audio director, construction sounds, `event_table.json` |
| `ui/` | Theme, vector icons, HUD root, top bar, `Loc` (texts), `Describe` (card texts from data), build menu and hover card, info panel, the small panels and the three screens (`Panels.cs`), `MatchHud` |
| `modes/` | What the program does after boot: `GameMode` (the game and its flow), the three scripted checks on top of it (`MatchTour`, `PlaytestBot`, `MatchBench`), sandbox, static shots, viewer, acceptance, stress, audio check; `AssetReport` (the contract checks) |
| `shaders/` | Ground, props, team colour, instanced units, world bars, two effect shaders, the optional outline pass |
| `vfx/` | Effect scenes, one file per effect id |
| `assets/fonts/` | Cinzel (headings) and Alegreya Sans (text), both under the SIL Open Font License, licence text next to each |

`Main.Instance` gives access to the long-lived parts: `Look`, `Battlefield`, `Rig`, `Effects`, `Audio`, `AudioDirector`, `Presenter`, `Ui`, `Quality`, `Args`. `Main.SetRaces(race0, race1)` rebuilds the battlefield, camera limits and ambience for another pair of races (the start screen uses it). `Main.Quit()` is the one way out: it clears the caches so Godot exits without leak messages.

### Data the client owns

Game rules stay in `game/data/`. What only concerns how the game looks and sounds is in `game/config/`, read through `app/ClientConfig.cs`; each file explains its keys in an `_about` entry.

| File | Holds |
|---|---|
| `config/client.json` | **The team colours** (blue `#3f6fd8`, red `#d8473f` as in the art bible, neutral) – the one place they are defined; `Palette` and `TeamColors` read them. Glow energy per asset folder and per id. The default race pair. `match`: the game speeds on offer and the speed above which effects are skipped. `build_hotkeys`. `numbers`: the floating damage numbers (on/off, cap, life time, merge window, what is hidden when zoomed far out) |
| `config/text.json` | Every text of the UI (§7, UI). Names of units, buildings, upgrades, races and AI levels are not here: they come from `game/data` |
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

`grain_cart` is in the env folder but is not dressing: it is the cart of the bread chain. A theme names it as `supply_cart` under `building_states`, and the match view walks one between every pair of linked buildings (§6).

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

### A real match, measured

`tools/capture.sh --bench=880 --seed=11 --races=verdant,highmark --ai=hard,hard --size=2560x1440`: the client plays AI against AI fast to minute 14:40 of the first round, returns to normal speed and measures eight seconds from each of three camera positions. 2560×1440 borderless, high preset, vsync off, HUD, bars, numbers and effects on; i7-12700K, RTX 3080, other work running on the machine.

| Camera | Units | Average | 1 % low | Slowest frame | Simulation per frame | Draw calls |
|---|---|---|---|---|---|---|
| Overview (whole field) | 287 | 3.50 ms (286 fps) | 89 fps | 31.9 ms | 0.10 ms | 449 |
| Default zoom on the fight | 306 | 3.20 ms (313 fps) | 186 fps | 6.4 ms | 0.04 ms | 338 |
| Closest zoom on the fight | 322 | 3.06 ms (327 fps) | 193 fps | 24.5 ms | 0.04 ms | 275 |

The frame is bound by the GPU (2.5–2.9 ms of it); the match view itself (units, bars, numbers, projectiles) and the simulation together stay under 1 ms on the CPU. The single slow frames are the first use of a unit type or a sound (bake, load) and the busy machine. The 60 fps target (16.7 ms) leaves a factor of four in the average.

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
| `@ability` | The unit's sound for the ability in the qualifiers: first by the ability's id (second qualifier), then by its type (first) |
| `@ability:<name>` | The unit's sound with exactly that name (`@ability:charge_hit`) |
| `@impact` | The impact sound for this attacker against this target's material (`impact_by_material` in the manifest; a unit's own `impact` wins) |
| `@building:place`, `:complete`, `:mature`, `:destroyed`, `:hit`, `:alarm` | That building's sound for the role |

`sfx_fallback` plays when the manifest has no entry. The full call is `Presenter.Raise(eventName, position, qualifier1, qualifier2, yaw, attacker, target, source, hitDelaySeconds)`: `attacker` and `target` are unit or building ids (for `@impact`), `source` names the individual emitter for per-source rate limits, e.g. `"castle0"`, and `hitDelaySeconds` is the time from the event to the blow for sounds that are timed to it. The event names and qualifiers the table expects are listed at its top.

Rate limits that are game logic are data in `config/audio.json` (`rate_limits`): a castle's alarm at most once per 12 s per castle, castle hit sounds at most every 500 ms per castle, the treant's regeneration sound every 4 s per unit, the gold tick every 800 ms. `timing` holds the two special cases from the audio notes: the elder walker's attack sound starts at the hit (delayed by the clip's `hit_seconds`), and the knight's charge impact has a lead time (see §10).

### Adding a sound

A new or retuned sound is a manifest change (audio designer). Which event plays it is an edit of `fx/event_table.json`. A new playback rule is an edit of `config/audio.json`. `--audio-check` then verifies loops, limits, ducking, beds and the impact table without making a sound.

## 6. How a match is shown

`game/LaneWars.csproj` references `src/LaneWars.Sim`. Four classes do the work; the rest of the client does not know the simulation exists.

| Class | Job |
|---|---|
| `match/MatchRunner.cs` | Loads `game/data` once (`MatchRunner.Data`), creates the `Match` from a `MatchSetup` (seed, race per side, AI level per side or none for a person), and steps it in fixed 50 ms ticks from the frame time, with `Speed` and `Paused`. Raises `Stepped` after **every** tick, so no event is lost when several ticks run in one frame, and gives `Alpha` (0–1) for drawing between the last two ticks. A long frame cannot start a spiral: at most `max(5, 4 × speed)` ticks run per frame and the rest of the time is dropped |
| `match/MatchView*.cs` | Shows the state and the events. Reads only |
| `match/PlacementController.cs` | The player's orders: building in hand, ghost, placing, selecting, upgrades |
| `modes/GameMode.cs` | The flow: start screen → match → banners between rounds → end screen → rematch or back; pause, speed, options. Creates a new `MatchView` and `PlacementController` for every match |

**Orders.** Everything that changes the match goes through `MatchRunner.Submit(command)`. It asks `CanPlace` / `CanUpgrade` first, stamps the command with the next tick, queues it and keeps it in a list. Seed plus that list is a complete replay, which is what the determinism check uses (§8).

**Units** (`MatchView.Units.cs`) are drawn by the instanced renderer. Position is interpolated between `PrevX/PrevY` and `X/Y`; facing turns towards the simulation's facing at a limited rate. The clip follows the simulation's action:

- *Moving*: `walk` (or `charge` while `IsCharging`, if the model has that clip), played at `actual speed / (stride_m / clip seconds)`, so feet match the ground also when a unit is slowed or pushed. A unit that is held up below 15 % of its speed stands idle instead of walking on the spot.
- *Attack started*: `attack` from the beginning, at the speed that puts the sidecar's `hit_seconds` exactly on the tick the simulation deals the damage or releases the projectile (`windup`). The attack sound gets the same delay if it carries its own impact. The speed is limited to 0.35–3.5×; the view counts how often the limit was needed and how many hits fell on another tick than the clip's (`MatchView.TimingReport()`, printed at every round end in automated runs).
- *Heal cast*: the `cast` clip fitted to the cast time.
- *Death*: `death` once, the body lies 1.6 s, then sinks and fades over 1.1 s.

Damaged units get a health bar (with a pale part that drains), a short flash on every hit, and damage numbers.

**Buildings** (`MatchView.Buildings.cs`) are `BuildingView`s: construction progress, sapling until mature for races that grow, complete, ruin with debris when destroyed (the ruin stays until something is built on its ground or the round ends). `work` loops while a spawner is producing or a producer still has room in the store; the quarry's stones show the player's stored Stone, spread over the producers oldest first. A building whose type changes (Market → Guild Hall) swaps its model. Castles are ordinary buildings of the simulation; `Battlefield.Castles` (scenery for the start screen) is hidden during a match. A gold bar above a building is construction or upgrade progress; a team-coloured bar is health and appears only when damaged.

**Projectiles** (`MatchView.Projectiles.cs`) are pooled models from `assets/models/projectiles/<id>.glb`. They start at the shooter's `projectile_origin` (turned with the shooter), end at the target's body height, follow the simulation's position with its arc (`ArcHeightMm × 4f(1−f)`), and point along their path.

**The grain cart** (`MatchView.Carts.cs`): for every working supply link (`Building.SupplierId`) a cart of the race's theme (`supply_cart` in `config/themes.json`) walks between the two buildings. It is decoration; the simulation knows nothing of it.

**Bars** (`match/WorldBars.cs`, `shaders/world_bar.gdshader`): every bar on the field is one instance of one MultiMesh, written each frame. **Numbers** (`match/FloatingNumbers.cs`): hits on one target within 0.45 s become one number that pops again; an area hit and reflected damage show one number for everything struck; at most 70 are on screen, and zoomed far out small numbers are left away. Colours: pale = normal, orange = strong against that armour, grey = weak, green = healing or a produced resource, gold with `+` = bounty. N or the pause menu turns damage numbers off. All values are in `config/client.json` → `numbers`.

**Ground marks** (`match/GroundMarks.cs`) draw the placement and selection hints: footprint outline (green / amber / red), the Bakery's ring and the buildings it reaches, the range ring of a building that needs a supplier with a line to the nearest one (green solid in range, red dashed out of range), lines to the buildings a new one would supply, and the working chains.

**Fast-forward.** Above speed 4.5 (`match.quiet_above_speed`) effects, sounds and numbers are skipped; the state is still shown every frame.

### Things the data may contain that the client has never seen

A second race needs entries in `game/data`, a theme in `config/themes.json`, and models and sounds named after the ids; no code. Whatever is missing degrades instead of failing, with one log line per id:

| Missing | Shown as |
|---|---|
| Unit model | The code-built stand-in figure in the team colour |
| Building model | A grey box of the footprint with a team-coloured roof and a label |
| Projectile model | A small team-coloured ball |
| Clip (`charge`, `cast`) | `walk` / `attack` / `idle` instead |
| Sound or effect for an event, an ability, an impact | Nothing, or the row's `sfx_fallback`; an unknown effect id is a dust puff |
| Event without a row in `fx/event_table.json` | Nothing |
| Text key in `config/text.json` | The key itself; ids used as names (`attack.<id>`, `armor.<id>`) show the id with a capital letter |
| Race without a theme | The neutral ground colours and no dressing |

New kinds of simulation events need a line in `MatchView.HandleEvents` to be presented; until then they are ignored. `tools/capture.sh --data=<dir> …` runs the client on a changed copy of the data to try this.

## 7. Adding content

### Effects (VFX)

The interface for the VFX pass is three things, and they stay as they are:

1. **An effect is an id.** `EffectSpawner.Spawn(id, position, yaw = 0, scale = 1, color = null)` plays it at a world position. The spawner resolves the id as a factory registered in code (`EffectSpawner.Register`, see `fx/BuiltinEffects.cs`), then as the scene `game/vfx/<id>.tscn`, then as a fallback puff with one warning.
2. **A scene per effect.** `vfx/dust_puff.tscn` is the worked example. Rules: the root is a `Node3D` at the effect origin; particle nodes are one-shot and not emitting (the spawner restarts them); nothing frees itself; the root's metadata `lifetime` gives the play time in seconds (otherwise the longest particle lifetime is used). Effects are pooled and capped at 48 playing per id and 320 in total; requests over the cap are dropped, not queued. `shaders/vfx_add.gdshader` and `vfx_soft.gdshader` are starting points for additive and soft particles.
3. **The table decides what plays when.** `fx/event_table.json` maps an event (optionally narrowed by one or two qualifiers) to `vfx`, `vfx_scale`, `height` and the sounds. To give an event its own effect, add `vfx/<id>.tscn` and write the id into the row; to treat a case differently, add a narrower row (`projectile_hit:siege`, `ability_triggered:charge`). No code changes.

The events the match raises, with their qualifiers and the position they are raised at:

| Event | Qualifiers | Position |
|---|---|---|
| `unit_spawned`, `unit_died` | unit id | The unit, on the ground |
| `attack_started` | unit id | The attacker |
| `building_attack` | building id | Upper part of the castle or tower |
| `projectile_fired` | shooter's id | The shooter's `projectile_origin` |
| `projectile_hit` | attack type, armor type | Impact point at the target's body height |
| `damage_dealt` | attack type, armor type | The target's body (melee hits only; a projectile's impact is `projectile_hit`) |
| `ability_started` | ability type (`charge`) | The unit, when it begins its charge run |
| `ability_triggered` | ability type, ability id | The unit (`charge`: at the hit; `heal`: at the cast; `reflect`, `death_burst`, `uproot` when they act) |
| `regenerated` | unit id | A unit that healed itself |
| `building_placed`, `building_completed`, `building_matured`, `building_destroyed` | building id | Centre of the footprint, on the ground |
| `chain_connected` | building id | The building whose supply link started to work |
| `castle_damaged` | castle id | The hit point on the castle |
| `upgrade_started`, `upgrade_completed` | upgrade id | The building (viewing player only) |
| `resource_produced` | resource id | The producer (viewing player only) |
| `gold_tick`, `bounty` | – | Camera focus / where the victim fell (viewing player only) |
| `round_started`, `round_ended`, `match_ended` | – / `won`·`lost` | Camera focus |

The two existing effects, `hit_spark` and `dust_puff`, are examples for the pipeline, not final art; every row marked with them is waiting for the VFX pass. Effects that should follow a unit, a trail on a projectile, or a persistent effect on a building (bread aura, sapling growth) have no hook yet: say what is needed and it becomes a call next to the existing ones in `MatchView`.

### Models

Put `<id>.glb` and `<id>.meta.json` in the right folder under `assets/models/`, run the import, then `tools/capture.sh --viewer=<id>` for one model or `--viewer=all` for everything. A building needs no client change; its construction site and ruin are picked by race and footprint. An environment model appears on the field once a recipe in `config/themes.json` names it.

### UI

`ui/UiTheme.cs` builds the one `Theme` (fonts, sizes, colours, panel, button and bar styles) and `ui/Icon.cs` draws the vector icons. The UI is laid out for 1920×1080 and scales with the window (`canvas_items` stretch, `expand` aspect), so panels anchor to edges and never use absolute screen positions. To add a panel: a `Control` class that builds its children in `_Ready`, takes its styles from `UiTheme`, exposes setters, and is added to `Ui.Hud`. `Ui.HudVisible` hides the whole HUD (F9). A panel that should not let clicks through to the world keeps the default mouse filter; purely decorative ones set `Ignore`.

| Piece | File | Notes |
|---|---|---|
| Top bar | `ui/TopBar.cs` | Gold, income and countdown to the next income tick, special resource with cap, both castles, unit counts, round score, round time (the last minute before the time limit counts down in red). Fed by `MatchHud` |
| Build menu, hover card | `ui/BuildMenu.cs` | One button per entry of the race's `BuildMenu`: hotkey, tier, name, cost, a stripe in the category colour. What cannot be paid is dimmed with the missing amount in red; clicking it says why. The card's text is built by `ui/Describe.cs` from the definitions and `combat.json` (strong ≥ 150 %, weak ≤ 75 %), so new content describes itself |
| Info panel | `ui/InfoPanel.cs` | The selected building: health, what it is doing, its upgrades with level, cost and state |
| Message line, banner, speed buttons, pause menu, start screen, end screen | `ui/Panels.cs` | The three screens share the `Modal` base |
| Glue | `ui/MatchHud.cs` | Reads the match every frame and fills the panels; turns button clicks into `PlacementController` calls |

**Texts.** Every string the player reads comes from `config/text.json` through `Loc.T("key", args…)`; names of things come from the game data. A translation is another copy of that file. A missing key shows as the key and is logged once.

## 8. Checks without a person

Nobody has to sit in front of the game to know whether it still works. All of these run in the real client; the windowed ones go through `tools/capture.sh`, so they are off-screen, unfocusable and silent.

**Autoplay** (`--autoplay`): AI against AI through the whole flow, start to end screen, then quit. Headless it is the quickest smoke test (a best of three in well under a minute at `--speed=40`): `"$GODOT" --headless --path game -- --autoplay --speed=40 --seed=7 --races=verdant,highmark`. The log has one `[game]` line per round with the result and one per match.

**The view does not disturb the simulation** (`--verify`, on in every automated run). At each round end `MatchRunner.VerifyAgainstHeadless` builds a second match from the same seed, feeds it the recorded commands at their ticks, steps it to the same tick without any view, and compares `Match.Checksum()`. The log says `[verify] round 1, tick 16946: client …, headless replay … -> same`. A difference is a failed run (exit code 1). This holds with a person's orders as well, because orders only enter through `MatchRunner.Submit`.

**Attacks line up with impacts** (`[timing]` line at each round end). For every melee hit and every shot the view compares the tick of the damage or launch with the tick its attack clip was fitted to. One round: 30,923 hits and launches, none on another tick, no clip outside the speed range it can be fitted in.

**The playtest bot** (`--playtest-bot`) is a player made of mouse and key events. It pushes real `InputEventMouseMotion`, `InputEventMouseButton` and `InputEventKey` objects into the window at pixel positions it works out from the controls and from the camera, so it uses the same code as a hand on the mouse: the start screen buttons, the build menu, the hover card, the placement preview, clicks on the ground and on buildings, the info panel, the pause menu and the hotkeys. First it runs a list of checks, then it plays the match on through the same path (saving for the next building of a fixed order, buying upgrades by clicking them). The exit code is 1 if a check failed.

What it checks: every choice on the start screen and Start; the round banner; the build menu shows the race's buildings; resting on a button opens the card; a click takes the building in hand and the ghost follows the cursor to the right cell; a left click places it and the gold is paid; a number key takes a building; Shift keeps it in hand for a second one; an occupied place is refused with a message and nothing is paid; right click and Esc put the building back; a building that cannot be paid is refused with the reason; a click on a roof selects that building and the panel names it; an upgrade button buys the upgrade; Esc opens the pause menu and the match stands still, Resume continues; P pauses; `.` and `,` and the speed buttons change the speed; the wheel zooms; the end screen appears and Back returns to the start screen.

Last run at 2560×1440: 36 checks, none failed, 24 buildings and 2 upgrades placed through the input path, state hash equal to the replay with those orders.

What the bot cannot tell: whether it *feels* right. Edge scrolling against a real screen edge, tooltips' delay, key layouts, focus when the window is clicked, and the sound are for a person (§10).

**Frame times** (`--bench`): §4.

**Data the client has never seen** (`--data=<dir>`): a copy of `game/data` with a unit, two buildings, a projectile and two abilities renamed plays a full round with stand-ins and one log line per id, same state hash as its replay (§6).

**Sound** (`--audio-check`): playback rules, loops and beds, muted (§5). **Models** (`--viewer=all`): §3.

## 9. The screenshot tours

Look at these after any change to the look or the HUD.

### Match tour

`tools/capture.sh --shots=<dir> [--seed=N --races=a,b --ai=x,y --speed=16]` plays an AI-against-AI match fast and returns to normal speed around each of these moments. Player 0 is the side whose HUD is shown. 1920×1080 unless `--size` says otherwise. A match takes four to six minutes of real time.

| Pictures | Moment |
|---|---|
| `m01_start_screen`, `m02_round_banner` | Before and at the start |
| `m03_early_overview`, `m04_early_base_p0`, `m05_early_base_p1` | 50 s in: first buildings, construction sites |
| `m06_first_clash`, `m07_first_clash_closeup` | The first fight in the lane |
| `m08_placement_preview`, `m09_placement_blocked` | A building in hand on a free place with its range and links, and on a place where it cannot stand |
| `m10_build_card` | The card of a build button |
| `m11_selected_building`, `m12_upgrade_card` | A selected building with its panel; the card of an upgrade |
| `m13_pause_menu` | Pause menu |
| `m14_mid_overview`, `m15_mid_default_view`, `m16_mid_fight`, `m17_mid_fight_closeup`, `m18_mid_base_p0`, `m19_mid_base_p1` | Four minutes in |
| `m20_late_overview`, `m21_late_fight`, `m22_late_fight_closeup`, `m23_late_cinematic` | Eight minutes in, or 90 units |
| `m24_castle_under_attack`, `m25_castle_destroyed` | A castle below 14 % and its fall |
| `m26_round_end_banner`, `m27_round_end_overview` | End of the round |
| `m30_end_screen` | Victory or defeat with the last round's numbers |

A moment that does not occur in a match (no castle falls when a round ends on time) is left out and named in the log.

### Static scene tour

`tools/capture.sh --sandbox --shots=<dir>` saves 19 pictures of the stage-1 demo scene (no match): the field and its dressing from fixed places.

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

## 10. Known gaps

- **No person has played it yet.** Every input path was driven by the bot with real input events, but a hand on the mouse is different. First things to try, and what could plausibly be wrong: edge scrolling at the real screen edges (too fast, too slow, or annoying while reaching for the HUD; F8 turns it off); middle-mouse drag direction; zoom towards the cursor; whether the hover card and the tooltips appear where expected and never under the cursor; the `,` and `.` speed keys and the number row on a non-US keyboard (all keys are bound by their position on the keyboard, not by the printed letter, so on a French layout the hint on a build button may differ from the key cap); Alt+Enter and F11; whether the window takes key input right after start without a click.
- **No sound has been listened to from the client.** Checks run muted and verify what plays when, not how the mix sounds in a 300-unit fight. Levels are in `config/audio.json`; the music beds are placeholders at −10 dB (the pause menu turns them off).
- `play.bat` and `tools/play.sh` were written and read but never started by an agent, because they open a focused window.
- Effects are the two stage-1 placeholders (`hit_spark`, `dust_puff`) on every event; heals, charges, splash and deaths have no effect of their own yet (§7). Effects that are already playing finish while the match is paused.
- The castle's ranged attack has no sound of its own in the manifest; it uses `bow_release` for both races.
- The knight's charge impact sound should start 100 ms before the hit; it starts at the hit, because the simulation announces the charge hit when it happens.
- Ruins are scenery: units walk through them, as the simulation has no obstacle there.
- A body that dies in a crowd sinks where it fell; there is no corpse limit other than the fade time.
- The start screen offers race and AI level only. No settings screen: quality (F6), music and damage numbers (pause menu), fullscreen (F11) are keys; nothing is saved between launches.
- No replay file and no save: seed plus command list would be enough to write one.
- The random start spread of sounds is quantised to rendered frames (about 7 ms at 144 fps, 17 ms at 60 fps), because voices are started from `_Process`.
- When a construction loop loses its voice to a nearer site it is asked for again every 1.5 s; with the default mode (`oneshots`) this does not occur.
