# Handoff – state on 2026-12-20

## Update 2026-12-19, third push (latest – read this first)

The owner stopped both agents by hand to move to another PC. Committed as it stood, mid-task.

- **Builds** without warnings. **316 of 317 simulation tests pass.** Failing: `AiTests.The_hard_ai_uses_every_part_of_the_game_the_easy_ai_only_the_basics` – expected while upgrades are being rebuilt; fix it, do not weaken it. The client was **not** re-run at this commit.
- **Design additions since the second push** (`GAME_DESIGN.md` §9): zone 28 × 20 with a wider lane (§9.1), upgrades belong to one building with Weapons / Armor / Drill tracks (§9.3), demolish (§9.4), allies never block (§9.5), Last Resort (§9.6), area casters `fire_slinger` / `mire_caller` with clump targeting (§9.7).
- **Simulation, done:** map is 28 × 20 with the castle at cell (12,8); demolish is implemented and documented in `SIM_API.md`; Last Resort exists (`Match.Powers.cs`). **In progress when stopped:** per-building upgrades – its last note was "now rewrite the upgrade tests and adapt the others". **Not started:** fortifications, specialisations, area casters (§9.7 was never sent to it), balance, AI.
- **Simulation, owed analysis** (owner's playtest finding: massed ranged units decide rounds): resting allies must keep personal space so a ranged block has depth; an equal-gold scenario mode in the AutoBattle tool and a diagnosis of the ranged critical mass; then proposals (shorter range, lost arrows, shields against Pierce, cavalry preferring ranged targets, area damage, upkeep only as a last resort). The owner prefers counters over a cap on army size unless they say otherwise.
- **Client, in progress when stopped:** Bread chain explanation – its last note was "now the supply status helper, world tags, always-on link lines and placement notes". Also on its list: demolish and Last Resort UI, minimap, per-building upgrade panel with level pips, the wider map from data, and the playable loop (start screen → placement → HUD → round and victory screens → rematch). Which of these are finished is unknown without checking.
- **Art:** paused since the fix pass. Owed: fortifications (§9.2), specialised units and buildings (§9.3), `fire_slinger`, `mire_caller`, `pitch_works`, `mire_pool` (+ sapling), projectiles `fire_pot`, `mire_pod`.
- **Owner's play feedback so far:** units jam when stacked; ranged mass decides rounds; the Farm's purpose was not clear in the game.

## Update 2026-12-20 (second push)

Both running agents were stopped by the usage limit mid-task again. Committed as it stood:
- **Design:** `GAME_DESIGN.md` §9 now also has demolish (§9.4), "units never block their own side" (§9.5), Last Resort (§9.6), the wider map (28 × 20 zone, §9.1) and per-building upgrade tracks (§9.3).
- **Simulation:** working on, in this order: stuck-units fix → wider map → demolish → Last Resort (`Match.Powers.cs` exists) → per-building upgrades → fortifications → specialisations → balance → AI. Its last note was "now add funnel tests (base wider than the lane) and run". The orchestrator fixed one compile error it left (`Match.Powers.cs`, `Armor` → `ArmorType`).
- **Tests:** 288 of 289 pass. Failing: `AiTests.A_higher_difficulty_wins_most_rounds_against_a_lower_one(medium, easy)` – Medium won 6 of 12 against Easy on the changed map. Expected until the AI is re-tuned for the new layout (last in the order); do not weaken the test.
- **Client:** working on demolish / Last Resort UI and the wider map; last note "now the adapter, the presentation and the camera shake". Not re-verified at this commit.

---


Written when the work moved to another PC. The agents that built this were stopped by a usage limit in the middle of their tasks, and their conversation context does not travel with the repo. This file says where each workstream stopped and what comes next. Delete or rewrite it once it is out of date.

## Setting up another PC

1. Install the .NET SDK (8 or newer; projects target `net8.0`), Godot **4.7.2 .NET** (the "mono" build) and, for art work only, Blender **4.5 LTS**.
2. Set two environment variables if the tools are not at the default paths in `tools/env.sh`:
   - `GODOT` → the Godot 4.7.2 .NET **console** executable
   - `BLENDER` → `blender.exe`
3. `dotnet build LaneWars.sln` and `dotnet test src/LaneWars.Sim.Tests`.
4. `play.bat` starts the game (it builds, and imports the assets on the first start, which takes a minute). `play.bat --autoplay` shows AI against AI.

`game/.godot/` (import cache) and `out/` (screenshots, balance output, acceptance pages) are not in git; they are recreated.

## What is verified at this commit

- The solution builds without warnings; 277 simulation tests pass.
- A headless AI-vs-AI match (Highmark against Verdant Choir, both Medium) runs to the end of a round in the real client, and the client's state checksum equals a headless replay.
- 99 models passed the in-engine acceptance run before the art fix pass; the fix pass itself was only checked in Blender.

## What is not verified

- **Nobody has played it.** Mouse and keyboard input (placement, camera drag, zoom, edge scroll, hotkeys, fullscreen) was only exercised by a bot through the same code path, never by hand.
- **Nobody has heard the audio.** All checks were measurements; see `docs/AUDIO.md` for the files to listen to first.
- The uncommitted-at-the-time work of the three agents below was committed as it stood. It compiles and the tests pass, but none of it had been reported as finished or reviewed.

## Workstreams

### Client (Godot, `game/`) – stage 2 "first playable match", interrupted
Brief: match runner, match view, player input, HUD, feedback, flow (start screen → rounds → victory screen), bot-driven checks, `play.bat`. Exists: `game/match/`, `game/modes/` (GameMode, PlaytestBot, MatchTour, MatchBench), `game/ui/` (BuildMenu, InfoPanel, MatchHud, Panels, Loc), `play.bat`, `tools/play.sh`. The agent's last note was "now the grouped build menu, the range rings and the bot helpers". Unknown without checking: which of start screen, round banners, victory screen, damage numbers, health bars, grain cart, and the `--shots` tour during a real match are finished. `docs/CLIENT.md` may lag behind the code.

Next: run `tools/capture.sh --playtest-bot` and the match tour, look at the screenshots, finish the list in the brief, then a human playtest. After that: replace the two placeholder effects with real VFX (a VFX artist has not started; the effect table and spawner are in `game/fx/`).

### Simulation (`src/`, `game/data/`) – stage 2, interrupted
Done and tested: Highmark (stage 1), Verdant Choir rules (`VerdantTests.cs`), the bigger map (zone 28 × 12 cells, castle at cell 12,4). In progress when stopped: documenting stage 2 additions in `docs/SIM_API.md`; AI tuning moved to data (`Ai/AiTuning.cs`), build-order search and counter tables in the AutoBattle tool (`Search.cs`, `Counters.cs`).

Not started: GAME_DESIGN.md §9.2 fortifications and §9.3 specialisations (20 new units), then cross-race balance and the AI acceptance target (no fixed build order above about 55% against Hard). Known weak spots from stage 1 are listed in `docs/BALANCE.md`: Hard loses to a simple fixed order, balance is a knife edge, Siege Workshop / Castle Walls / Monastery are rarely worth building.

Order agreed: fortifications → specialisations → balance → AI.

### Art (`art/blender/`, `game/assets/models/`) – fortification stage, barely started
All base art for both races is done (99 models, art bible in `docs/ART_BIBLE.md`). The art lead had just received the fortification brief (GAME_DESIGN.md §9.2): walls that tile on the grid, towers with two upgrade tops, traps, artillery, support buildings, 1×1 construction and ruin states, new projectiles. No fortification model exists yet.

After that: 20 specialised units and 20 specialised-building looks (§9.3), preferably as variations of the base scripts. Still open from the fix pass: Archery Range, Market and Bakery look too alike from above.

### Audio (`art/audio/`, `game/assets/audio/`) – delivered, unheard
100 sounds, playback system implemented. Open: `elder_walker` has no impact sound entry; music beds are placeholders; sounds for fortifications and specialised units do not exist.

### Not started at all
VFX pass, UI polish, menus beyond the start screen, settings screen, QA pass, export/packaging of a build, multiplayer (design milestone 6).

## How the team was run

One orchestrator session, specialists as background agents with fixed directory ownership (see `CLAUDE.md`), the orchestrator reviewing renders and screenshots and committing. Running more than two or three agents at once exhausted the 5-hour usage limit several times; two at a time is the practical ceiling.
