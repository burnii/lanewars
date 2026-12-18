# Lane Wars – Audio

Every sound in the game is synthesized by the scripts in `art/audio/`. There are no samples and
no downloaded packs: the scripts are the source, the WAV files in `game/assets/audio/` are build
output that is committed so the game runs without regenerating them.

**Status: nobody has listened to these files yet.** The author of the scripts cannot hear. Every
file was checked by measurement (level, spectrum balance, attack, tails, loop seams, layering,
musical key) and by looking at its spectrogram, and the recipes are built from physically
motivated parts. That finds broken, clipped, harsh, off-key or mis-timed sounds; it cannot tell
whether a sound is *pleasing*. Section 9 says which families to trust and which to audition first.

Contents: 1 style · 2 how it is made · 3 regenerate / add a sound · 4 mix targets ·
5 what the playback system must support · 6 which sound goes with what · 7 the full list ·
8 what was verified · 9 quality assessment · 10 open points

## 1. Style rules

- **Stylized, warm, a little exaggerated.** Impacts have a clear body (wood, plate, stone, flesh)
  and a small transient; nothing is raw noise or a bare tone. Peaks are rounded by a soft clip in
  mastering, which is what makes a hit sound "fat" instead of "clicky".
- **Combat is built to be heard a hundred at a time.** Combat sounds are 0.1–0.4 s long, dipped
  around 3 kHz, band-limited to 8 kHz and carry little energy below 150 Hz. Twenty-four copies of
  the brightest one (`hit_melee_metal`) still have only about a quarter of their energy in 2–6 kHz.
- **Rare events are the big sounds.** Building completed, castle alarm, castle destroyed, Elder
  Walker, round and match stingers get length, low end, reverb and melody.
- **Two races, two palettes.**
  - *Highmark Kingdom*: wood, steel, leather, cloth, stone; hammer and saw; war horn and bells.
    Dry and material. The only voices are the monks' low chant.
  - *Verdant Choir*: breathy sung voices (formant synthesis), creaking wood, leaves, soft chimes,
    drops of sap and "glow" tones.
- **One key: D.** Every pitched Verdant sound uses D major pentatonic (D E F♯ A B) and every
  glide lands on one of those notes, so many spirits at once make a chord. Highmark horns and
  bells use D E G A B (no third), which cannot clash with it. Stingers, UI chimes and music are in
  D as well. Consequence for playback: sounds marked *fixed (in key)* must **not** be
  pitch-randomised; they have variations on different notes instead.
- **Spirit sizes are vocal registers.** Thornling: small and high (A5–D6, short "ee").
  Seedcaster: tuned hollow pops (D5–A5). Bloom Oracle: clear soprano "ah" with chimes (D5–A5).
  Mossback Treant: bass grunt and hum (D2–A2). Elder Walker: a low choir (D2–F♯3).

## 2. How it is made

`art/audio/lwsynth/` is a small numpy-only synthesis library (Blender's bundled Python has no
scipy, so filters, reverb, PNG output and the font are all local code).

| Module | Contents |
|---|---|
| `core.py` | sample rate (44.1 kHz), seeded RNG per sound, envelopes, oscillators (sine, band-limited additive, FM, wavefolder), white/pink/brown noise, `E()` energy and `P()` power normalisation for balancing layers |
| `filters.py` | RBJ biquads (low/high/band-pass, peak, shelves) applied exactly in the frequency domain; time-varying TPT state-variable filter for sweeps |
| `parts.py` | the building blocks: `thump`, `noise_hit`, `click`, `whoosh`, `cloth`; modal synthesis (`strike`, `excite`) with mode sets for wood, plate metal, bell, bar, stone, membrane, hollow body; Karplus-Strong and additive plucked strings; `bell`, `chime`, `glow`, `sparkle`, `drip`, `horn`, `drum`, `coin`, `chirp`; textures `creak` (stick-slip), `rustle` (leaf grains), `debris`, `wind` |
| `voice.py` | breathy formant voice: additive harmonics through a five-formant vowel table, vibrato, drift, unison detune, breath noise |
| `fx.py` | convolution reverb with synthesized impulse responses (early reflections + band-dependent decay), tanh saturation, look-ahead limiter, chorus, echo, resampling/varispeed, stereo tools, the `Mix` canvas (also wrap-around for loops) |
| `registry.py` | categories with mix targets and playback hints, the `@sound` decorator, the shared mastering chain |
| `analysis.py` | BS.1770 K-weighted loudness, spectral and envelope metrics, loop-seam checks, spectrogram and contact-sheet PNG writer |
| `wavio.py` | 16-bit WAV writer (with a `smpl` loop chunk for loops) and reader |

Recipes live in `art/audio/sounds/`, one module per family: `combat.py`, `units_highmark.py`,
`units_verdant.py`, `buildings.py`, `ui.py`, `ambience.py`, `music.py`; `mapping.py` says which
sound belongs to which unit, building and event.

A recipe is a function `(rng, variation) -> samples`. Typical shape of an impact:

```
transient (1–2 ms band-limited click)
+ body    (modal strike: the material's resonances, contact time = hardness)
+ weight  (short pitch-dropping sine, kept 9–12 dB under the body for light hits)
+ detail  (splinters, grit, rattle, shaft quiver)
→ 3 kHz dip → a touch of outdoor reverb → mastering
```

**Mastering** (the same for every file, in `registry.finalize`): 28 Hz high-pass, category
band-limit, trim of leading silence and of the tail below −56 dB, fades (0.5 ms in, up to 30 ms
out), gain to the category loudness, then the peak ceiling: percussive material is soft-clipped by
a few dB (drive capped per category), sustained and tonal material is only limited transparently
or turned down. No file touches full scale.

**Determinism:** each sound's random generator is seeded from its id and variation number
(CRC32), so a run always produces the same bytes, in any order and with any number of worker
processes.

## 3. Regenerate, review, add a sound

```sh
PY=D:/tools/blender-4.5.18-windows-x64/4.5/python/bin/python.exe   # any Python 3 with numpy works
$PY -B art/audio/generate.py                    # everything: WAVs, manifest, previews, QA, the table in this file (~1 min)
$PY -B art/audio/generate.py --family combat --table   # one family, print metrics
$PY -B art/audio/generate.py --only heal               # ids containing "heal"
$PY -B art/audio/stacktest.py                   # layering, battle mix and key tests (needs the WAVs)
```

A full run writes:

| Output | What |
|---|---|
| `game/assets/audio/{sfx,ui,ambience,music}/*.wav` | the sounds |
| `game/assets/audio/manifest.json` | ids, files, category, loop/tonal flags, pitch range, length, trigger, per-category playback hints, and the unit/building/event mapping |
| `art/audio/previews/<family>_NN.png` | contact sheets: waveform + log-frequency spectrogram (40 Hz–20 kHz, ticks every 100 ms) of every file, with length, peak, loudness, centroid, attack and the energy split low/low-mid/mid/high-mid/high |
| `art/audio/previews/loop_seams.png` | the end of each loop followed by its start |
| `art/audio/previews/metrics.json`, `qa_report.txt` | all measurements; automatic checks (must report 0 errors) |
| `art/audio/previews/stack_*.png`, `stack_battle.png`, `stack_report.txt` | from `stacktest.py` |

Partial runs (`--only`, `--family`) write `_partial_*.png` sheets and do not touch the QA report
or this file. `stacktest.py` also writes `out/audio/stack_battle.wav`, six seconds of simulated
late-game combat: the quickest way for a human to judge the combat set as a whole.

**To add a sound:** add a function to the right module in `art/audio/sounds/`:

```python
@sound("my_sound", "combat_hit", 4, trigger="DamageDealt, ...", desc="what you hear")
def my_sound(rng, v):
    m = Mix()
    m.add(E(strike(rng, modes_wood(rng, V(rng, 300, 0.1)), 0.2, 0.4)))   # body
    m.add(E(click(rng)), db=-8)                                            # transient
    return space(soften(m.out()), rng)
```

- Pick the category from section 4: it sets folder, mono/stereo, loudness, band-limit and the
  playback hints. Use `E()` for hits, plucks and decaying notes and `P()` for held tones, so the
  dB offsets between layers mean what they say.
- Draw every random value from `rng` (never `np.random`), so the result stays reproducible.
- Pitched sounds: use notes from `common.VERDANT_NOTES` / `HIGHMARK_NOTES` and pass `tonal=True`.
- Loops: pass `loop=True`, build on `Mix(wrap=length)` and pass `circular=True` to filters and
  reverb (see `ambience.py`); keep the loop point off a note onset.
- Add the id to `sounds/mapping.py` if a unit, building or event should use it, run the family,
  **look at the sheet**, then run everything and check that the QA report has no errors.

## 4. Mix targets and playback hints per category

Loudness is K-weighted (BS.1770). One-shots are normalised on their loudest 200 ms window
(sounds shorter than that count as padded with silence, so a tick is not as loud as a thud);
loops, stingers and music on gated integrated loudness. "Volume" is the suggested bus/player
gain on top of the file level; the file levels are deliberately healthy so 16 bits are used.

| Category | Folder | Ch | File level | Peak ceiling | Band-limit | Volume | Pitch | Max voices | Cooldown per id | Ref / max distance |
|---|---|---|---|---|---|---|---|---|---|---|
| `combat_hit` | sfx | mono | −21 LUFS | −4 dBFS | 8 kHz | −6 dB | ±1.5 st | 10 | 40 ms | 14 / 70 m |
| `combat_attack` | sfx | mono | −23 | −6 | 8 kHz | −8 dB | ±1.5 st | 8 | 50 ms | 14 / 70 m |
| `unit_death` | sfx | mono | −21 | −4 | 9 kHz | −6 dB | ±1 st | 6 | 60 ms | 14 / 70 m |
| `unit_spawn` | sfx | mono | −24 | −6 | 9 kHz | −9 dB | ±1 st | 4 | 120 ms | 12 / 60 m |
| `ability` | sfx | mono | −20 | −3 | 10 kHz | −5 dB | ±0.7 st | 6 | 80 ms | 16 / 80 m |
| `heavy` | sfx | mono | −17 | −2 | 10 kHz | −3 dB | ±1 st | 4 | 100 ms | 22 / 110 m |
| `building` | sfx | mono | −18 (−16 complete/destroyed, −22 hammer/creak, −24 saw) | −3 | 11 kHz | −4 dB | ±0.5 st | 4 | 100 ms | 20 / 100 m |
| `building_loop` | sfx | mono | −25 (hammer loop about −33: sparse hits at the peak ceiling) | −6 | 9 kHz | −10 dB | fixed | 3 | – | 10 / 45 m |
| `castle` | sfx | mono | −15 | −1.5 | full | −1 dB | fixed | 2 | 400 ms | 40 / 200 m |
| `economy` | sfx | mono | −23 | −6 | 10 kHz | −8 dB | ±1 st | 4 | 60 ms | 12 / 60 m |
| `ui` | ui | stereo | −21 (hover −29, snap −28, panels/gold tick −25) | −3 | full | −4 dB | fixed | 4 | 30 ms | – |
| `stinger` | ui | stereo | −16 integrated | −1.5 | full | −2 dB | fixed | 1 | – | – |
| `ambience` | ambience | stereo | −27 integrated | −6 | full | −6 dB | fixed | 3 | – | – |
| `music` | music | stereo | −20 integrated | −2 | full | −8 dB | fixed | 1 | – | – |

Sounds flagged *tonal* override the pitch column with 0. The same numbers are in
`manifest.json` under `categories` (and per sound as `pitch_semitones`), so the client does not
need to copy this table. All of it is a starting point to be tuned by ear in the running game.

## 5. What the playback system must support

1. **Variations:** pick a random file of the id, never the same one twice in a row.
2. **Random pitch** per play within ±`pitch_semitones` (0 for tonal sounds and loops) and
   ±1.5 dB of random volume.
3. **Voice limit per category** (`max_voices`). When full: drop the new sound if it is quieter
   (farther from the listener) than everything playing, otherwise steal the oldest voice.
4. **Cooldown per sound id** (`cooldown_ms`): two starts of the same id closer than this are
   merged into one. Identical sounds a few milliseconds apart comb-filter instead of adding.
5. **Spread starts inside a simulation tick.** The simulation runs at 20 Hz, so every sound of a
   tick would start on the same audio frame. Delay each by a random 0–45 ms; without this a
   melee line sounds like a machine gun locked to 50 ms.
6. **Priority when voices are short:** castle > stingers > heavy > ability > unit_death >
   combat_hit > combat_attack > unit_spawn/economy.
7. **Positional playback** for everything in `sfx/` (mono). With a top-down camera, put the
   listener at the point on the ground the camera looks at (a few metres up), not at the camera,
   otherwise everything is equally far away; scale by zoom. Inverse-distance attenuation with
   the category's reference distance as unit size, no sound beyond `max_distance_m`, reduced
   panning strength (~0.6) and a gentle distance low-pass (about 5 kHz at max distance).
8. **Non-positional stereo** for `ui/`, `ambience/`, `music/`.
9. **Loops:** `amb_*`, `music_*`, `construction_loop_highmark`, `growth_loop_verdant` are
   sample-exact loops over the whole file. The WAVs carry a `smpl` loop chunk, which Godot's WAV
   importer turns into forward looping when the import option *Loop Mode* is "Detect From WAV"
   (the default). **This import path has not been run** (the audio task may not start Godot):
   check one loop in the engine, and if it does not loop set *Loop Mode = Forward* for these files.
10. **Ambience:** `amb_battlefield_wind` always on; cross-fade `amb_highmark` / `amb_verdant`
    by which base the camera is near (both at −inf in mid-lane is fine).
11. **Buses:** Master ← {Combat, Units, Abilities, Heavy, Buildings, Economy} ← SFX; UI;
    Ambience; Music. A limiter on Master (ceiling −1 dB). Duck Music and Ambience by 3–4 dB
    while a stinger or a `castle` sound plays.
12. **Rate limits that are game logic, not mixing:** `castle_alarm_*` on the first hit and then
    at most every ~12 s; `castle_hit_*` at most ~2 per second; `mossback_treant_regen` once when
    regeneration starts, not every tick; `gold_tick` once per income tick.
13. **Construction:** either scatter `construction_hammer` (every 0.3–0.9 s) and
    `construction_saw` one-shots, or play the loop; not both. Same for `growth_creak` versus
    `growth_loop_verdant`.
14. **Timing:** `elder_walker_attack` (the stomp) contains its own impact; start it so the thud
    lands on the hit frame (the thud is at the start of the file). `knight_charge_impact`
    has 100 ms of rushing air before the crash: start it 100 ms before the hit if possible.

## 6. Which sound goes with what

The authoritative table is `art/audio/sounds/mapping.py`, exported as `units`, `buildings`,
`impact_by_material` and `events` in `manifest.json`. In short:

- **AttackStarted / ProjectileFired** → `units[id].attack`.
- **DamageDealt / ProjectileHit** → depends on the *attacker's* `impact` and the *target's*
  `material`: melee units play `hit_melee_<material>`, the Longbowman `arrow_impact_<material>`,
  Monk `magic_impact`, Trebuchet `boulder_impact`, Seedcaster `seedcaster_impact`, Bloom Oracle
  `bloom_oracle_impact`; the Elder Walker has none (see timing above).
- **Materials:** militia = shield; knight = metal; longbowman, monk, seedcaster, bloom oracle =
  flesh; trebuchet and all other Verdant units = wood; Highmark buildings = stone or wood
  (per building in the mapping), Verdant buildings = wood.
- **UnitDied / UnitSpawned** → `units[id].death` / `.spawn`.
- **AbilityTriggered / Heal** → `units[id].abilities[...]`: Knight `knight_charge` (run starts)
  and `knight_charge_impact` (the double-damage hit), Monk `monk_heal`, Thornling
  `thornling_thorns`, Treant `mossback_treant_regen`, Bloom Oracle `bloom_oracle_heal`,
  Elder Walker `elder_walker_uproot`.
- **BuildingPlaced / Completed / Destroyed** → per race (`building_place_*`,
  `building_complete_*`, `building_destroyed_*`); Verdant also `building_mature_verdant` when
  Rootgrowth finishes.
- Generic ids (`swing_whoosh`, `bow_release`, `magic_cast`, `siege_launch`, `heal`) are
  fallbacks for units without a bespoke sound, e.g. the later races.

Event names follow the list in ARCHITECTURE.md §3; adjust to the real names in `SIM_API.md`.

## 7. The full list

100 sound ids, 255 files, 38 MB (ambience 12.7 MB and music 8.7 MB are most of it; everything
else is 16.6 MB). "Level" is the measured file loudness.

<!-- BEGIN SOUND TABLE (generated by art/audio/generate.py) -->

### Combat (generic, by attack type and material)

| Id | Files | Category | Length | Level | Pitch | Trigger | What you hear |
|---|---|---|---|---|---|---|---|
| `hit_melee_shield` | `sfx/hit_melee_shield_01..05.wav` (5) | combat_hit | 0.11-0.14 s | -22 LUFS | +-1.5 st | DamageDealt, melee attacker, target material 'shield' | Blade or spear on a wooden shield with an iron boss: woody knock, short metal rattle |
| `hit_melee_metal` | `sfx/hit_melee_metal_01..05.wav` (5) | combat_hit | 0.14-0.17 s | -22 LUFS | +-1.5 st | DamageDealt, melee attacker, target material 'metal' (plate armour) | Blade on plate armour: damped clank with a short blade ring |
| `hit_melee_flesh` | `sfx/hit_melee_flesh_01..05.wav` (5) | combat_hit | 0.13 s | -21 LUFS | +-1.5 st | DamageDealt, melee attacker, target material 'flesh' (cloth, leather, soft plants) | Dull thud with a soft smack and a little cloth |
| `hit_melee_wood` | `sfx/hit_melee_wood_01..05.wav` (5) | combat_hit | 0.14-0.16 s | -22 LUFS | +-1.5 st | DamageDealt, melee attacker, target material 'wood' (bark, treants, siege frames) | Hollow woody knock with a crack and a few splinters |
| `hit_melee_stone` | `sfx/hit_melee_stone_01..04.wav` (4) | combat_hit | 0.14-0.16 s | -22 LUFS | +-1.5 st | DamageDealt, melee attacker, target material 'stone' (Highmark buildings, castle) | Dry stone tock with a blade chip and falling grit |
| `swing_whoosh` | `sfx/swing_whoosh_01..04.wav` (4) | combat_attack | 0.17-0.21 s | -23 LUFS | +-1.5 st | AttackStarted, any melee unit without its own attack sound | Weapon swing: band-passed air sweep up and down |
| `bow_release` | `sfx/bow_release_01..05.wav` (5) | combat_attack | 0.16-0.20 s | -23 LUFS | +-1.5 st | ProjectileFired, Pierce attack from a bow (generic) | Bow twang (Karplus-Strong string going slack), limb knock, arrow leaving |
| `arrow_impact_flesh` | `sfx/arrow_impact_flesh_01..04.wav` (4) | combat_hit | 0.15 s | -22 LUFS | +-1.5 st | ProjectileHit, arrow, target material 'flesh' | Soft 'thup' and a short shaft quiver |
| `arrow_impact_wood` | `sfx/arrow_impact_wood_01..04.wav` (4) | combat_hit | 0.21 s | -21 LUFS | +-1.5 st | ProjectileHit, arrow, target material 'wood' or 'shield' | 'Thock' into wood with the shaft humming |
| `arrow_impact_metal` | `sfx/arrow_impact_metal_01..04.wav` (4) | combat_hit | 0.14-0.15 s | -21 LUFS | +-1.5 st | ProjectileHit, arrow, target material 'metal' | Glancing 'tink' off plate and the shaft clattering away |
| `arrow_impact_stone` | `sfx/arrow_impact_stone_01..03.wav` (3) | combat_hit | 0.17 s | -22 LUFS | +-1.5 st | ProjectileHit, arrow, target material 'stone' | Stone tick and the shaft bouncing off |
| `magic_cast` | `sfx/magic_cast_01..04.wav` (4) | combat_attack | 0.48-0.54 s | -23 LUFS | fixed (in key) | ProjectileFired / AttackStarted, Magic attack (generic) | Glassy FM bell that scoops up into its note, a quick rising run of sparkles, airy sweep |
| `magic_impact` | `sfx/magic_impact_01..04.wav` (4) | combat_hit | 0.32-0.34 s | -21 LUFS | fixed (in key) | ProjectileHit / DamageDealt, Magic attack (generic) | Soft folded blip, a puff, and a few sparkles from the key |
| `heal` | `sfx/heal_01..04.wav` (4) | ability | 0.80-0.84 s | -20 LUFS | fixed (in key) | Heal (generic fallback when the healer has no own sound) | Warm glow swell, two rising chimes and a soft shimmer |
| `siege_launch` | `sfx/siege_launch_01..03.wav` (3) | heavy | 0.59-0.69 s | -17 LUFS | +-1 st | ProjectileFired, Siege attack (generic) | Frame creak, arm swoosh, beam slam and counterweight thud |
| `boulder_impact` | `sfx/boulder_impact_01..04.wav` (4) | heavy | 0.60-0.67 s | -18 LUFS | +-1 st | ProjectileHit, Siege projectile | Deep boom, stone crack, earth and a scatter of rubble |
| `knight_charge_impact` | `sfx/knight_charge_impact_01..03.wav` (3) | heavy | 0.38-0.46 s | -17 LUFS | +-1 st | DamageDealt with the Knight's charge (first hit, double damage) | Short rush of air, then a heavy crash of plate on shield with a low punch |

### Highmark units

| Id | Files | Category | Length | Level | Pitch | Trigger | What you hear |
|---|---|---|---|---|---|---|---|
| `militia_attack` | `sfx/militia_attack_01..04.wav` (4) | combat_attack | 0.19-0.21 s | -23 LUFS | +-1.5 st | AttackStarted, unit militia | Spear thrust: quick rising rush of air, leather creak, shield strap knock |
| `militia_death` | `sfx/militia_death_01..03.wav` (3) | unit_death | 0.44 s | -21 LUFS | +-1 st | UnitDied, unit militia | Body falls, shield drops and wobbles to rest, a buckle rings |
| `militia_spawn` | `sfx/militia_spawn_01..02.wav` (2) | unit_spawn | 0.30-0.32 s | -24 LUFS | +-1 st | UnitSpawned, unit militia | Two boot steps and gear settling |
| `longbowman_attack` | `sfx/longbowman_attack_01..05.wav` (5) | combat_attack | 0.20-0.24 s | -23 LUFS | +-1.5 st | ProjectileFired / AttackStarted, unit longbowman | Longbow: deeper twang than the generic bow, longer arrow hiss |
| `longbowman_death` | `sfx/longbowman_death_01..03.wav` (3) | unit_death | 0.35-0.40 s | -21 LUFS | +-1 st | UnitDied, unit longbowman | Soft fall and the bow clattering on the ground |
| `longbowman_spawn` | `sfx/longbowman_spawn_01..02.wav` (2) | unit_spawn | 0.31-0.32 s | -24 LUFS | +-1 st | UnitSpawned, unit longbowman | Arrows rattle in the quiver, a test pluck of the string |
| `knight_attack` | `sfx/knight_attack_01..04.wav` (4) | combat_attack | 0.29-0.33 s | -23 LUFS | +-1.5 st | AttackStarted, unit knight | Heavy sword swing from horseback: low rush, blade sings, armour shifts |
| `knight_charge` | `sfx/knight_charge_01..03.wav` (3) | ability | 0.55-0.57 s | -20 LUFS | +-0.7 st | AbilityTriggered charge (Knight starts its first attack run) | Quickening hoofbeats, armour ringing, a swell of air |
| `knight_death` | `sfx/knight_death_01..03.wav` (3) | unit_death | 0.42-0.50 s | -21 LUFS | +-1 st | UnitDied, unit knight | Heavy fall in full plate: crash, clatter of pieces, low thud |
| `knight_spawn` | `sfx/knight_spawn_01..02.wav` (2) | unit_spawn | 0.57-0.60 s | -24 LUFS | +-1 st | UnitSpawned, unit knight | Horse snorts and stamps, harness jingles |
| `monk_attack` | `sfx/monk_attack_01..04.wav` (4) | combat_attack | 0.35-0.39 s | -23 LUFS | fixed (in key) | ProjectileFired / AttackStarted, unit monk | A small hand bell struck once with a soft breath of air: the monk's rebuke |
| `monk_heal` | `sfx/monk_heal_01..04.wav` (4) | ability | 1.30-1.49 s | -20 LUFS | fixed (in key) | Heal, healer unit monk | Chant: two low voices on an open fifth, a soft bell on top |
| `monk_death` | `sfx/monk_death_01..03.wav` (3) | unit_death | 0.45-0.48 s | -21 LUFS | fixed (in key) | UnitDied, unit monk | Robes fold, prayer beads scatter, the hand bell rolls away muted |
| `monk_spawn` | `sfx/monk_spawn_01..02.wav` (2) | unit_spawn | 0.53-0.59 s | -24 LUFS | fixed (in key) | UnitSpawned, unit monk | One ring of the hand bell and the rustle of robes |
| `trebuchet_attack` | `sfx/trebuchet_attack_01..03.wav` (3) | heavy | 0.78-0.82 s | -17 LUFS | +-1 st | ProjectileFired / AttackStarted, unit trebuchet | Bigger, slower siege release: rope groan, long arm swoosh, beam slam, frame rattle |
| `trebuchet_death` | `sfx/trebuchet_death_01..02.wav` (2) | heavy | 1.02-1.05 s | -18 LUFS | +-1 st | UnitDied, unit trebuchet | The frame cracks and collapses in a pile of timber |
| `trebuchet_spawn` | `sfx/trebuchet_spawn_01..02.wav` (2) | unit_spawn | 0.91-0.95 s | -24 LUFS | +-1 st | UnitSpawned, unit trebuchet | Heavy wheels roll out over planks, the frame creaks |

### Verdant Choir units

| Id | Files | Category | Length | Level | Pitch | Trigger | What you hear |
|---|---|---|---|---|---|---|---|
| `thornling_attack` | `sfx/thornling_attack_01..04.wav` (4) | combat_attack | 0.21-0.23 s | -23 LUFS | fixed (in key) | AttackStarted, unit thornling | A thin switch through the air, a twig snap and a tiny sung 'ee' |
| `thornling_thorns` | `sfx/thornling_thorns_01..04.wav` (4) | combat_hit | 0.14-0.16 s | -25 LUFS | fixed (in key) | AbilityTriggered thorns (Thornling returns melee damage) | Dry prickle of thorns with one small glassy ping |
| `thornling_death` | `sfx/thornling_death_01..03.wav` (3) | unit_death | 0.34-0.36 s | -21 LUFS | fixed (in key) | UnitDied, unit thornling | Twigs snap, a small voice falls a fifth and fades into leaves |
| `thornling_spawn` | `sfx/thornling_spawn_01..02.wav` (2) | unit_spawn | 0.27 s | -24 LUFS | fixed (in key) | UnitSpawned, unit thornling | A sprout pops out of the nest with a rising chirp |
| `seedcaster_attack` | `sfx/seedcaster_attack_01..05.wav` (5) | combat_attack | 0.12-0.15 s | -23 LUFS | fixed (in key) | ProjectileFired / AttackStarted, unit seedcaster | A tuned hollow 'pok' as the pod fires, a puff of air, the seed whistling off |
| `seedcaster_impact` | `sfx/seedcaster_impact_01..04.wav` (4) | combat_hit | 0.18-0.22 s | -21 LUFS | +-1.5 st | ProjectileHit, seedcaster seed (small splash) | Wet splat, two sap bloops, a puff of pollen and scattering seeds |
| `seedcaster_death` | `sfx/seedcaster_death_01..03.wav` (3) | unit_death | 0.34-0.39 s | -21 LUFS | fixed (in key) | UnitDied, unit seedcaster | The pod bursts, a voice sinks a fourth, pollen settles |
| `seedcaster_spawn` | `sfx/seedcaster_spawn_01..02.wav` (2) | unit_spawn | 0.33 s | -24 LUFS | fixed (in key) | UnitSpawned, unit seedcaster | Two pods pop open a fifth apart and a short 'oh' answers |
| `mossback_treant_attack` | `sfx/mossback_treant_attack_01..04.wav` (4) | combat_attack | 0.35-0.39 s | -23 LUFS | fixed (in key) | AttackStarted, unit mossback_treant | A heavy limb swings: low rush of air, bark creaks, a short bass grunt |
| `mossback_treant_regen` | `sfx/mossback_treant_regen_01..03.wav` (3) | ability | 1.03-1.09 s | -20 LUFS | fixed (in key) | AbilityTriggered regeneration (Treant starts healing out of combat) | Sap rising: two soft glow notes, a small squeak of growing wood, leaves, a low hum |
| `mossback_treant_death` | `sfx/mossback_treant_death_01..03.wav` (3) | unit_death | 1.00-1.04 s | -21 LUFS | fixed (in key) | UnitDied, unit mossback_treant | The trunk cracks, groans down a fifth and falls in a crash of branches and leaves |
| `mossback_treant_spawn` | `sfx/mossback_treant_spawn_01..02.wav` (2) | unit_spawn | 0.81 s | -24 LUFS | fixed (in key) | UnitSpawned, unit mossback_treant | Roots pull free of the earth with a long creak and a low hum |
| `bloom_oracle_attack` | `sfx/bloom_oracle_attack_01..04.wav` (4) | combat_attack | 0.45-0.57 s | -23 LUFS | fixed (in key) | ProjectileFired / AttackStarted, unit bloom_oracle | A short sung 'ah', a petal chime an octave above, a quick rising sparkle |
| `bloom_oracle_impact` | `sfx/bloom_oracle_impact_01..03.wav` (3) | combat_hit | 0.28-0.32 s | -21 LUFS | fixed (in key) | ProjectileHit / DamageDealt, attacker bloom_oracle | A puff of petals with a few sparkles |
| `bloom_oracle_heal` | `sfx/bloom_oracle_heal_01..04.wav` (4) | ability | 1.05-1.27 s | -20 LUFS | fixed (in key) | Heal, healer unit bloom_oracle (every 6 s) | Three rising chimes over a breathy three-voice 'oh-ah' and a warm glow |
| `bloom_oracle_death` | `sfx/bloom_oracle_death_01..03.wav` (3) | unit_death | 0.68-0.70 s | -21 LUFS | fixed (in key) | UnitDied, unit bloom_oracle | Three chimes tumble down, a sigh falls a fifth, petals drift |
| `bloom_oracle_spawn` | `sfx/bloom_oracle_spawn_01..02.wav` (2) | unit_spawn | 0.57-0.63 s | -24 LUFS | fixed (in key) | UnitSpawned, unit bloom_oracle | A flower opens: a voice blooms from 'oo' to 'ah' with one chime |
| `elder_walker_attack` | `sfx/elder_walker_attack_01..03.wav` (3) | heavy | 0.73-0.77 s | -17 LUFS | +-1 st | AttackStarted / DamageDealt, unit elder_walker (stomp) | Stomp: a huge hollow thud, bark groaning, earth and stones jumping, the crown shaking |
| `elder_walker_uproot` | `sfx/elder_walker_uproot_01..03.wav` (3) | heavy | 1.56-1.60 s | -17 LUFS | fixed (in key) | AbilityTriggered uproot (Elder Walker tears out an enemy building in its path) | Roots strain and snap, masonry and timber break, the ground rumbles, a low choir swells |
| `elder_walker_death` | `sfx/elder_walker_death_01..02.wav` (2) | heavy | 1.95-1.98 s | -20 LUFS | fixed (in key) | UnitDied, unit elder_walker | A giant tree falls: sharp crack, long groan, the crown rushing down, a ground-shaking crash, branches and leaves, the choir sinking away |
| `elder_walker_spawn` | `sfx/elder_walker_spawn_01..02.wav` (2) | heavy | 2.06 s | -17 LUFS | fixed (in key) | UnitSpawned, unit elder_walker | The Ancient Seed opens: a deep four-part choir chord swells over a slow creak and leaves |
| `elder_walker_step` | `sfx/elder_walker_step_01..03.wav` (3) | unit_spawn | 0.31-0.33 s | -24 LUFS | +-1 st | Optional: Elder Walker walk animation footfall (client-side) | One heavy footfall: soft low thud, bark creak, a little earth |

### Buildings and castles

| Id | Files | Category | Length | Level | Pitch | Trigger | What you hear |
|---|---|---|---|---|---|---|---|
| `building_place_highmark` | `sfx/building_place_highmark_01..02.wav` (2) | building | 0.32 s | -19 LUFS | +-0.5 st | BuildingPlaced, race highmark | Foundation set: a beam and a stone block come down, dust puffs out |
| `building_place_verdant` | `sfx/building_place_verdant_01..02.wav` (2) | building | 0.73-0.75 s | -18 LUFS | fixed (in key) | BuildingPlaced, race verdant | A seed is pressed into soft earth: muffled thump, crumbling soil, a drop of sap and one glow note |
| `construction_hammer` | `sfx/construction_hammer_01..05.wav` (5) | building | 0.14-0.17 s | -22 LUFS | +-1 st | While a Highmark building is under construction: one hit at random intervals (0.3-0.9 s) | Single mallet blow on a wooden peg |
| `construction_saw` | `sfx/construction_saw_01..03.wav` (3) | building | 0.66-0.74 s | -24 LUFS | +-1 st | While a Highmark building is under construction: occasional saw stroke between hammer hits | One push-pull of a hand saw through a plank |
| `construction_loop_highmark` | `sfx/construction_loop_highmark_01.wav` (1) | building_loop loop | 4.00 s | -33 LUFS | fixed | Alternative to the one-shots: loop on a Highmark building while it is under construction | 4 s loop: two carpenters hammering in an uneven rhythm with a saw in between |
| `growth_creak` | `sfx/growth_creak_01..04.wav` (4) | building | 0.46-0.51 s | -22 LUFS | +-0.5 st | While a Verdant sapling building grows: occasional one-shot | Young wood stretching: a rising creak, a small pop, leaves |
| `growth_loop_verdant` | `sfx/growth_loop_verdant_01.wav` (1) | building_loop loop | 4.00 s | -25 LUFS | fixed (in key) | Alternative to the one-shots: loop on a Verdant building while it is a sapling | 4 s loop: soft D/A hum with slow shimmer, leaf movement, two quiet creaks and a sap drop |
| `building_complete_highmark` | `sfx/building_complete_highmark_01.wav` (1) | building | 1.76 s | -18 LUFS | fixed (in key) | BuildingCompleted, race highmark | Last hammer blow, then a short horn call rising a fifth with one bell stroke |
| `building_complete_verdant` | `sfx/building_complete_verdant_01.wav` (1) | building | 1.66 s | -16 LUFS | fixed (in key) | BuildingCompleted, race verdant | The sapling opens: three voices bloom into a D major chord, chimes run up, leaves unfold |
| `building_mature_verdant` | `sfx/building_mature_verdant_01.wav` (1) | building | 1.80 s | -17 LUFS | fixed (in key) | Rootgrowth: a Verdant building matures (3 minutes after placement) | Deeper than 'complete': a low hum rises an octave into a chord of bells of sap, wood stretches |
| `building_destroyed_highmark` | `sfx/building_destroyed_highmark_01..03.wav` (3) | building | 1.20-1.36 s | -17 LUFS | +-0.5 st | BuildingDestroyed, race highmark | Walls give way: crack, boom, tumbling stone and timbers, dust |
| `building_destroyed_verdant` | `sfx/building_destroyed_verdant_01..03.wav` (3) | building | 1.46-1.50 s | -18 LUFS | fixed (in key) | BuildingDestroyed, race verdant | The living wood splits and topples, leaves pour down, a voice sighs away |
| `castle_hit_highmark` | `sfx/castle_hit_highmark_01..03.wav` (3) | heavy | 0.68-0.75 s | -18 LUFS | +-1 st | DamageDealt, target highmark_castle (rate-limit to ~2 per second) | Something heavy hits thick masonry: dull boom, mortar and chips fall |
| `castle_hit_verdant` | `sfx/castle_hit_verdant_01..03.wav` (3) | heavy | 0.80-0.82 s | -17 LUFS | +-1 st | DamageDealt, target verdant_castle (rate-limit to ~2 per second) | A blow against the great tree: deep hollow knock, bark splinters, the crown shivers |
| `castle_alarm_highmark` | `sfx/castle_alarm_highmark_01.wav` (1) | castle | 2.51 s | -15 LUFS | fixed (in key) | Own highmark_castle takes damage (first hit, then at most every ~12 s) | Alarm bell hammered five times, quickening, over a two-note war horn |
| `castle_alarm_verdant` | `sfx/castle_alarm_verdant_01.wav` (1) | castle | 2.94 s | -15 LUFS | fixed (in key) | Own verdant_castle takes damage (first hit, then at most every ~12 s) | The grove cries out: voices rock urgently between A and B over a hollow-log drum roll and a low call |
| `castle_destroyed_highmark` | `sfx/castle_destroyed_highmark_01.wav` (1) | castle | 4.44 s | -15 LUFS | fixed (in key) | RoundEnded: highmark_castle destroyed (positional, at the castle) | The keep comes down: a great crack, long avalanche of stone, the tower bell falls and tolls once, dust |
| `castle_destroyed_verdant` | `sfx/castle_destroyed_verdant_01.wav` (1) | castle | 4.15 s | -17 LUFS | fixed (in key) | RoundEnded: verdant_castle destroyed (positional, at the castle) | The heart-tree dies: a rending crack, a long falling groan, the choir sinking from a chord to one low note, the crash, and leaves raining down |

### Economy, interface and stingers

| Id | Files | Category | Length | Level | Pitch | Trigger | What you hear |
|---|---|---|---|---|---|---|---|
| `button_hover` | `ui/button_hover.wav` (1) | ui | 0.10 s | -29 LUFS | fixed | UI: pointer enters a button | Barely-there wooden tick |
| `button_click` | `ui/button_click.wav` (1) | ui | 0.13 s | -21 LUFS | fixed | UI: button pressed | Soft wooden 'tok' with a little weight |
| `panel_open` | `ui/panel_open.wav` (1) | ui | 0.23 s | -25 LUFS | fixed | UI: a panel or menu opens | Paper/cloth sweep upward and a light knock |
| `panel_close` | `ui/panel_close.wav` (1) | ui | 0.22 s | -25 LUFS | fixed | UI: a panel or menu closes | The same sweep downward, lower knock |
| `placement_snap` | `ui/placement_snap.wav` (1) | ui | 0.10 s | -28 LUFS | fixed | UI: the building ghost snaps to another grid cell | Tiny dry tick |
| `placement_valid` | `ui/placement_valid.wav` (1) | ui | 0.37 s | -21 LUFS | fixed | UI: PlaceBuilding command accepted | A firm knock and two soft rising chime notes (A-D) |
| `placement_invalid` | `ui/placement_invalid.wav` (1) | ui | 0.29 s | -21 LUFS | fixed | UI: PlaceBuilding rejected (blocked cell, out of range) | Two dull, low knocks: 'no' |
| `gold_tick` | `ui/gold_tick.wav` (1) | ui | 0.35 s | -25 LUFS | fixed (in key) | GoldTick (income arrives, every 10 s) | Three coins settle with a faint D-A shimmer; quiet, it plays all match long |
| `coin_bounty` | `sfx/coin_bounty_01..04.wav` (4) | economy | 0.13-0.19 s | -23 LUFS | +-1 st | Bounty (kill reward), positional at the dead unit | One or two small coins flipping out |
| `purchase` | `ui/purchase.wav` (1) | ui | 0.61 s | -21 LUFS | fixed (in key) | Gold spent: building bought or upgrade started | A handful of coins counted out and a bright confirming ping |
| `not_enough_gold` | `ui/not_enough_gold.wav` (1) | ui | 0.28 s | -21 LUFS | fixed | UI: purchase refused, not enough gold or special resource | An empty purse: two muted metal clunks falling in pitch, and a cloth pat |
| `stone_produced` | `ui/stone_produced.wav` (1) | ui | 0.39 s | -21 LUFS | fixed | ResourceProduced stone (Quarry) | Chisel tick, a block knocked loose, it lands |
| `sap_produced` | `ui/sap_produced.wav` (1) | ui | 0.65 s | -21 LUFS | fixed (in key) | ResourceProduced sap (mature Verdant building drips) | Two fat drops of sap and a soft F#-A glow |
| `bread_connected` | `ui/bread_connected.wav` (1) | ui | 1.13 s | -21 LUFS | fixed (in key) | Bread chain completed (Farm-Mill-Bakery connected); optional | Grain pours, the mill turns once, three warm plucked notes rise |
| `upgrade_complete` | `ui/upgrade_complete.wav` (1) | ui | 0.92 s | -21 LUFS | fixed (in key) | Upgrade finished | Anvil ding, four chimes climbing D-A-D-A, a sparkle on top |
| `countdown_tick` | `ui/countdown_tick.wav` (1) | ui | 0.14 s | -23 LUFS | fixed | UI: pre-round countdown, once per second | Wood block tick |
| `round_start` | `ui/round_start.wav` (1) | stinger | 2.83 s | -16 LUFS | fixed (in key) | Round begins | Two war-drum beats and a horn call rising a fifth |
| `round_won` | `ui/round_won.wav` (1) | stinger | 2.70 s | -16 LUFS | fixed (in key) | RoundEnded, local player won the round | Quick rising horn fanfare D-A-D, bells and a bright choir chord |
| `round_lost` | `ui/round_lost.wav` (1) | stinger | 3.63 s | -16 LUFS | fixed (in key) | RoundEnded, local player lost the round | A muffled drum and horns stepping down A-G-D, one low bell |
| `match_won` | `ui/match_won.wav` (1) | stinger | 4.52 s | -16 LUFS | fixed (in key) | MatchEnded, local player won the series | Victory: drum pick-up, a horn fanfare over D-G-A-D, pealing bells and the choir on the final chord |
| `match_lost` | `ui/match_lost.wav` (1) | stinger | 5.72 s | -16 LUFS | fixed (in key) | MatchEnded, local player lost the series | Defeat: slow drum, horns sinking A-G-F-D over a low drone, a bell tolling twice, wind |

### Ambience

| Id | Files | Category | Length | Level | Pitch | Trigger | What you hear |
|---|---|---|---|---|---|---|---|
| `amb_battlefield_wind` | `ambience/amb_battlefield_wind.wav` (1) | ambience loop | 24.00 s | -27 LUFS | fixed | Always on, neutral bed over the lane | Open-field wind with slow gusts, a faint whistle in the strong ones, dry grass moving |
| `amb_highmark` | `ambience/amb_highmark.wav` (1) | ambience loop | 24.00 s | -27 LUFS | fixed | Bed near a Highmark base (cross-fade by camera position) | A quiet village behind the lines: light breeze, songbirds, a far anvil and hammering, a banner flapping, one distant bell |
| `amb_verdant` | `ambience/amb_verdant.wav` (1) | ambience loop | 24.00 s | -27 LUFS | fixed (in key) | Bed near a Verdant base (cross-fade by camera position) | A singing grove: leaves moving in waves, a soft choir chord (D-A-D-F#) breathing in and out, wind-chimes and spirit chirps in the key, drops of sap, old wood creaking |

### Music (optional)

| Id | Files | Category | Length | Level | Pitch | Trigger | What you hear |
|---|---|---|---|---|---|---|---|
| `music_highmark` | `music/music_highmark.wav` (1) | music loop | 22.86 s | -20 LUFS | fixed (in key) | Optional music bed while playing Highmark (or in menus) | 84 BPM, 8 bars: plucked lute arpeggios over D-G-A-D, plucked bass, frame drum, soft horn pad, a recorder melody from bar 3 |
| `music_verdant` | `music/music_verdant.wav` (1) | music loop | 26.67 s | -20 LUFS | fixed (in key) | Optional music bed while playing Verdant Choir (or in menus) | 72 BPM, 8 bars: breathing choir chords D - Bm - A(sus) - D6, a kalimba-like chime arpeggio, hollow-log pulse, a soprano line, leaves |

<!-- END SOUND TABLE -->

## 8. What was verified, and how

Automatic checks on every file (`qa_report.txt`, 0 errors): peak under the category ceiling;
no DC offset; first sample near zero (no click); last 10 ms below −48 dBFS (no cut tail); loudness
within tolerance of the target; not a bare tone (no single partial with more than 93 % of the
energy); not bare noise; combat sounds under 0.75 s with less than 40 % of their energy in
2–6 kHz; format (44.1 kHz, 16 bit, mono for positional, stereo otherwise) re-read with Python's
own `wave` module.

By eye, on the contact sheets: every family was rendered and looked at, and recipes were changed
because of what the pictures and numbers showed. Examples of what that caught:

- The first melee hits were 75 % sub-200 Hz thump, indistinguishable between materials: layers
  are now balanced by energy instead of peak, and the body dominates.
- Magic cast and heal were nearly pure sine tones (72–89 % of the energy in one partial): rebuilt
  with inharmonic FM, chime partials and sparkle runs.
- Breath noise drowned the choir harmonics: lowered 8 dB.
- The ambience beds were a flat wall of noise with the birds and chimes invisible: wind now rides
  a slow gust envelope and sits 10 dB lower.
- A loop seam landed on a note onset in the music: loop points moved 40 ms before the downbeat.

Loop seams (`loop_seams.png`, numbers in `metrics.json`): the step from the last to the first
sample is between 0.00× and 0.72× of an ordinary sample-to-sample step in all seven loops, and
there is no high-frequency burst at any seam.

Layering (`stack_report.txt`):

- 24 plays of one sound inside a second keep their spectrum: the worst cases for 2–6 kHz energy
  are `hit_melee_metal` 24 %, `thornling_attack` 20 %, `thornling_thorns` 18 %.
- Battle mix: 337 events requested in 6 s, 318 played after voice limits and cooldowns; peak
  −4.2 dBFS before any master limiter, −21.5 LUFS integrated, 7 % of the energy in 2–6 kHz,
  18 % below 200 Hz, centroid about 820 Hz. That is warm and has headroom; it may be *too* soft
  (see below). If the low end piles up in the real game, high-pass the Combat bus around 90 Hz.
- Key: with every tonal Verdant unit sound playing at once, 98 % of the tonal energy between
  100 Hz and 4 kHz sits on D, E, F♯, A, B.

(The numbers above are from the run that produced the committed files; `stacktest.py` reprints them.)

## 9. Honest quality assessment

Confidence here means "the measurements and pictures match what a good example of this sound
looks like". It does not mean someone enjoyed hearing it.

| Family | Confidence | Why |
|---|---|---|
| Melee and arrow impacts, coins, hammer, UI knocks | **High** | Modal synthesis of struck objects is well understood; spectrograms show the right picture (broadband onset, highs dying first, a few resonances), levels and stacking are measured. Main risk: too dull. They were deliberately kept soft in the high-mids; if they lack bite, lower the `soften()` dip or raise the `click` layers. |
| Boulder, castle hits, collapses, stomp | **High–medium** | Boom + crack + rubble + dust is a robust recipe. Risk: the low end is felt differently on real speakers; the debris may sound "sprinkled" rather than like rubble. |
| Bow twang, whooshes, cloth | **Medium** | Structure is right, but whooshes are the kind of sound where character lives in details a spectrogram hides. |
| Bells, chimes, glow, sap drops, pod pops | **Medium–high** | Tuned, clean, in key (measured). Bell partials follow real bell ratios. Risk: slightly "synthetic glockenspiel" rather than cast bronze. |
| War horns | **Medium** | Brightness follows loudness as in brass and there is a pitch scoop, but brass realism is hard; they may read as a synth brass pad. They only need to read as "horn call". |
| Verdant and monk voices | **Medium–low, listen first** | The formant model is standard and the harmonics, vowel formants, vibrato and key are verified. Whether it sounds like enchanting forest spirits or like a 1990s vocoder cannot be measured. This is the identity of a whole race, so it matters most. High voices (Thornling) have few harmonics below 8 kHz and may sound like a whistle. |
| Wood creaks | **Medium–low** | Stick-slip pulse trains through wood resonances are the textbook method, but creaks easily sound like a ratchet or a zipper if the pulse rate is wrong. Used in Treant, Elder Walker, trebuchet and growth sounds. |
| Horse snort (`knight_spawn`), saw | **Low** | Plausible on paper; easy to get comically wrong. Cheap to drop: both are garnish. |
| Ambience | **Medium** | Seamless (measured), balanced, events are visible above the bed. Synthetic wind is usually acceptable; synthetic birds are the risk. |
| Stingers | **Medium–low** | Notes, timing and balance are deliberate (D–A–D fanfare; A–G–F–D for defeat). Whether they feel triumphant or sad is a matter for ears. |
| Music | **Low** | Correct notes in the right key at the right time, exact loops, sane levels. That is not the same as good music. Treat as placeholder; ship only after a human likes it. |

**The ten files to listen to first** (they decide whether the approach works):

1. `out/audio/stack_battle.wav` – six seconds of late-game combat; the whole combat set at once (run `stacktest.py`)
2. `sfx/hit_melee_shield_01.wav` – the most frequent sound of the game
3. `sfx/hit_melee_metal_01.wav` – the brightest repeating sound
4. `sfx/bloom_oracle_heal_01.wav` – Verdant voice + chimes: the race's identity
5. `sfx/thornling_attack_01.wav` – the high voice most likely to sound like a whistle
6. `sfx/elder_walker_spawn_01.wav` – the low choir
7. `sfx/monk_heal_01.wav` – the chant
8. `sfx/castle_alarm_highmark_01.wav` – bell and war horn
9. `sfx/mossback_treant_death_01.wav` – creak, fall, voice: the riskiest texture
10. `ui/match_won.wav` – the fanfare; then `ambience/amb_verdant.wav` if there is time

If 4–7 are wrong, the fix is in `lwsynth/voice.py` and `sing()` (breath level, `tilt`, vowel
choice, vibrato) and applies to every voice at once. If 2–3 are dull or harsh, the knobs are the
layer levels in `combat.py` and the `lp`/`clip` values of the `combat_hit` category.

## 10. Open points

- Loop import into Godot is unverified (section 5, point 9).
- Files are 16-bit PCM WAV; no Ogg encoder is available without installing software. If
  download size matters, set the Godot import compression of `ambience/` and `music/` to QOA.
- `manifest.json` sits in `game/assets/audio/`; the client may read it or copy the values into
  its own data table. Event and ability names in it are the audio side's guesses.
- Not made: Cinder Foundry and Tideborn sounds, per-tier building variants, bread-cart sounds,
  unit selection or voice lines, separate "under attack" sounds for ordinary buildings.
- `elder_walker_step` is optional and needs an animation event on the client side.
