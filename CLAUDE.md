# Lane Wars

Lane-based auto-battler (Godot 4.7.2, C#). Design: [docs/GAME_DESIGN.md](docs/GAME_DESIGN.md). Architecture and the contracts between code, data and art: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md). Read both before changing anything. Where each workstream stands: [docs/HANDOFF.md](docs/HANDOFF.md).

## Scope of the current production push

Design-doc milestones 1–5 with two playable races (Highmark Kingdom, Verdant Choir), 1v1 player vs AI, plus stylized VFX and SFX. Multiplayer (milestone 6) is not built now, but the simulation must stay lockstep-ready.

## Layout

| Path | What | Depends on Godot |
|---|---|---|
| `src/LaneWars.Sim/` | Deterministic game simulation, data loading, AI | No, never |
| `src/LaneWars.Sim.Tests/` | xUnit tests for the simulation | No |
| `src/LaneWars.AutoBattle/` | Console tool: AI-vs-AI matches for balancing | No |
| `game/` | Godot project: rendering, UI, input, audio, VFX | Yes |
| `game/data/` | JSON game data (units, buildings, races, combat matrix, map) | – |
| `game/assets/` | Exported models (`.glb`), audio, UI textures | – |
| `art/blender/` | Blender Python scripts that generate every model | – |
| `docs/` | Design, architecture, art bible, balance notes | – |
| `tools/` | Build, test and capture scripts | – |

## Tools on this machine

Neither Godot nor Blender is on PATH. `tools/env.sh` exports both; on another machine set the `GODOT` and `BLENDER` environment variables instead of editing paths. Defaults:

- Godot: `D:/Godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe`
- Blender 4.5 LTS: `D:/tools/blender-4.5.18-windows-x64/blender.exe` (run with `--background --python script.py`)
- .NET SDK 9/10 with the 8.0 runtime; all projects target `net8.0`.

## Commands

```sh
dotnet build LaneWars.sln -nologo -v q          # build everything
dotnet test src/LaneWars.Sim.Tests -nologo      # simulation tests
"$GODOT" --headless --path game --import        # (re)import assets after adding files
tools/capture.sh <game args>                    # windowed run, off-screen and unfocusable
```

## Rules

- **Never open a window that takes focus.** The owner works on this PC while agents run. Windowed Godot runs go through `tools/capture.sh` only, take many screenshots per launch, and are never run in a loop. Blender always runs with `--background`. Prefer headless runs whenever no pixels are needed.
- **Never kill processes by name** (`taskkill /IM`, `Stop-Process -Name`). The owner may have their own Godot or Blender open. Stop only processes you started, by id.
- **No values in code.** Costs, stats, timers, the combat matrix and map sizes live in `game/data/*.json`. Balancing must not need a code change.
- **The simulation uses integers only** and has no Godot reference. See ARCHITECTURE.md, "Determinism".
- **Original content only.** No names, text or assets from Warcraft 3 or Castle Fight, and no downloaded asset packs: every model comes from a script in `art/blender/`.
- **Look at what you made.** Code is checked by building and running tests; anything visual is checked by rendering or capturing an image and viewing it. Do not report visual work as done without having looked at it.
- **Stay in the directories your task names.** Several agents work in this repo at once. Do not reformat, move or "tidy" files you do not own; report problems in other areas instead of fixing them.
- **Do not run git commands that change the repo** (`add`, `commit`, `checkout`, `stash`, `reset`). The orchestrator commits. Godot's importer may rewrite `game/project.godot`; leave such changes alone.
- Large temporary files go under `D:/git/LaneWars/out/` (gitignored), never on `C:`.
