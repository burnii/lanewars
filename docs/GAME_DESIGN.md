# Lane Wars – Game Design Document

Working title: **Lane Wars**. A lane-based auto-battler in the spirit of the Warcraft 3 custom map "Castle Fight", with original races, names and art.

This document is the source of truth for design decisions made so far. Sections marked **TBD** are not designed yet: propose values, put them in data files, and do not treat them as final.

## 1. Concept

Two sides face each other across a single lane, each with a castle. Players never control units. They place buildings; each building spawns one unit type on a timer; units walk the lane, fight whatever they meet, and attack the enemy castle. All strategy is in economy, building choice, building placement and counter-picking.

- **Win condition:** destroy the enemy castle. Matches are best of three rounds.
- **Player input:** place building, upgrade building. Nothing else.
- **Camera:** top-down / isometric, 3D low-poly models.

## 2. Core rules

### Buildings
Each building has: cost, build time, tier (1–3), spawn interval, the unit it spawns, HP, armor type. Some buildings are economy or support buildings and spawn nothing.

### Units
Units spawn at their building, move along the lane toward the enemy castle, and attack the nearest enemy in range. Each unit has: HP, damage, attack type, armor type, attack speed, range, move speed, and optionally one ability.

### Combat matrix
Damage dealt as % of base damage, attack type (rows) against armor type (columns).

| Attack \ Armor | Light | Medium | Heavy | Fortified |
|---|---|---|---|---|
| Normal | 100 | 150 | 100 | 70 |
| Pierce | 200 | 75 | 90 | 35 |
| Magic | 125 | 75 | 200 | 35 |
| Siege | 100 | 50 | 100 | 150 |
| Chaos | 100 | 100 | 100 | 100 |

Buildings and castles use Fortified armor. Chaos ignores armor and is reserved for a few late-game units.

## 3. Economy (general)

- **Gold** arrives every 10 seconds (one "tick"). Start: 200 gold, +10 gold per tick.
- Every building placed adds income: +2 per tick for Tier 1, +4 for Tier 2, +6 for Tier 3.
- Kills pay a small bounty, roughly 2–10 gold by unit tier.
- Each race has one **special resource** that gates Tier 3, and one **unique mechanic**.

Balance target: an "economy first" opening and an "army first" opening should be about equally strong.

## 4. Race 1 – Highmark Kingdom (starter race, build this first)

A grounded medieval kingdom in the style of The Settlers and Age of Empires: farmers, smiths, soldiers. No magic beyond monks. Easy difficulty.

### Resources
1. **Gold** – as in section 3.
   - **Market:** 150 gold, +8 gold per tick. Each additional Market costs 25 gold more than the last.
   - **Guild Hall** (upgrade of a Market): 250 gold, +15 gold per tick.
2. **Stone** (Tier 3 resource)
   - **Quarry:** 120 gold, produces 1 Stone every 45 seconds, stores at most 5.
   - Spent on the Trebuchet and on upgrades (e.g. castle walls, Knight armor – upgrades TBD).
3. **Bread** (a supply, never spent)
   - Chain: **Farm** (60 gold) → **Mill** (80 gold) → **Bakery** (100 gold). The three must be placed near each other to connect.
   - Military buildings in range of a connected Bakery spawn **20% faster**.
   - If any link is destroyed, the bonus stops until it is rebuilt.
   - Visual: small carts carry grain between the buildings (cosmetic only).

### Military roster

| Unit | Building | Tier | Cost | Attack / Armor | Role and ability |
|---|---|---|---|---|---|
| Militia | Barracks | 1 | 80 gold | Normal / Medium | Cheap spear-and-shield frontline |
| Longbowman | Archery Range | 1 | 110 gold | Pierce / Light | Long range, low HP |
| Knight | Stable | 2 | 260 gold | Normal / Heavy | Fast; first hit is a charge for double damage |
| Monk | Monastery | 2 | 220 gold | Magic / Light | Heals nearby soldiers; weak attack |
| Trebuchet | Siege Workshop | 3 | 450 gold + 2 Stone | Siege / Fortified | Huge range vs buildings; cannot hit units up close |

Matchups: strong vs Cinder Foundry, weak vs Verdant Choir.

### Art direction
Wood, stone, cloth and steel. Royal blue tabards as team colour on every unit. Tidy fields, cosy villages. Palette: `#1a2238` night blue, `#3f6fd8` royal blue, `#e7c27a` gold, `#8a8f99` stone, `#6b4a32` wood, `#3d5f36` grass.

## 5. Later races (designed, build after Highmark works)

### Race 2 – Verdant Choir
Singing forest spirits. Slow start, strong late. Easy difficulty.
- **Mechanic – Rootgrowth:** new buildings are saplings with spawn interval +40%. After 3 minutes they mature and spawn 15% faster than normal.
- **Economy:** Sap Well raises income. Mature buildings drip **Sap**, the Tier 3 resource.
- **Matchups:** strong vs Highmark, weak vs Cinder Foundry.

| Unit | Building | Tier | Cost | Attack / Armor | Ability |
|---|---|---|---|---|---|
| Thornling | Bramble Nest | 1 | 90 gold | Normal / Medium | Returns 10% of melee damage |
| Seedcaster | Pollen Spire | 1 | 110 gold | Pierce / Light | Ranged, small splash |
| Mossback Treant | Root Hollow | 2 | 220 gold | Normal / Heavy | Regenerates out of combat |
| Bloom Oracle | Moonpetal Shrine | 2 | 240 gold | Magic / Medium | Heals most wounded ally every 6 s |
| Elder Walker | Ancient Seed | 3 | 480 gold + 2 Sap | Siege / Fortified | Uproots enemy buildings in its path |

### Race 3 – Cinder Foundry
Clay and iron golems fired in furnaces. Medium difficulty.
- **Mechanic – Heat:** a Furnace gives nearby buildings Heat: +25% spawn speed. At 100 Heat a building overheats and pauses for 15 s.
- **Economy:** Coal Bunker raises income. **Ore**, the Tier 3 resource, comes from an Ore Drill that can be upgraded twice.
- **Matchups:** strong vs Verdant Choir, weak vs Tideborn.

| Unit | Building | Tier | Cost | Attack / Armor | Ability |
|---|---|---|---|---|---|
| Slag Brute | Smelter Pit | 1 | 100 gold | Normal / Medium | Leaves burning slag on death |
| Rivet Gunner | Rivet Works | 1 | 120 gold | Pierce / Medium | Fires faster the longer it shoots |
| Kiln Golem | Firing Kiln | 2 | 260 gold | Normal / Heavy | Below 30% HP deals +50% damage |
| Ember Mortar | Mortar Yard | 2 | 240 gold | Siege / Medium | Longest range, fragile up close |
| Bellows Colossus | Great Forge | 3 | 520 gold + 2 Ore | Siege / Fortified | Cone of fire; slowest unit |

### Race 4 – Tideborn (outline only)
Coral-shelled sea folk. Pierce and Magic attacks, Heavy and Light armor.
- **Mechanic – Tide:** every 90 s, high tide boosts all Tideborn units by 20% for 20 s.
- Roster and economy: **TBD**.

## 6. Technical guidelines

- **Engine: not decided.** Recommendation is Godot 4 (free, light, suits the genre). Confirm with the project owner before scaffolding.
- **Data-driven:** all buildings, units, costs, timers and the combat matrix live in data files (JSON or engine resources), never hard-coded. Balancing must not require code changes.
- **Deterministic simulation:** fixed timestep, seeded RNG, simulation separated from rendering. This keeps lockstep multiplayer possible later (only "place building X at Y" commands are sent).
- **Movement:** simple steering along the lane, no full pathfinding. Use a spatial grid for "nearest enemy in range".
- **Scale target:** several hundred units on screen in late game.
- **Headless auto-battle mode:** run many AI-vs-AI matches without rendering, to find overpowered buildings.
- **Assets:** low-poly stylized 3D with a shared palette and a team-colour material. Prototype with free CC0 packs (KayKit, Quaternius); custom units can come later. Do not use names or assets from Warcraft 3 or Castle Fight.

## 7. Milestones

1. **MVP:** one lane, two castles, gold ticks, Highmark Barracks and Archery Range, Militia and Longbowman, combat matrix, a simple AI that builds something every N seconds, win/lose screen.
2. **Full Highmark:** all five military buildings, Market and Guild Hall, Quarry and Stone, the Bread chain with range bonus, unit abilities.
3. **Readability:** health bars, damage numbers, team colours, placement preview showing Bakery range.
4. **Second race:** Verdant Choir, then mirror and cross-race balancing with the auto-battle mode.
5. **Rounds and polish:** best of three, menus, sound.
6. **Multiplayer:** lockstep networking.

## 8. Open questions (TBD)

- Unit stats: HP, damage, attack speed, range, move speed for every unit.
- Spawn interval and build time for every building; building HP.
- Castle HP and whether the castle attacks.
- Lane dimensions, building grid size, and range of the Bakery / Furnace auras.
- Exact bounty values per tier.
- Highmark upgrades bought with Stone.
- Tideborn roster.
- Team size (1v1 only, or 2v2 and up).
