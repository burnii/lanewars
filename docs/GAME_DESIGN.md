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

## 9. Expansion: fortified bases, special buildings and specialisations

Added 2026-12-19 at the project owner's request. Ids in this section are fixed (models, sounds and data join on them). Costs, stats and limits are proposals to be tuned in data. Everything here applies to both playable races; later races get their own versions.

### 9.1 Bigger build zone, castle in the middle

- The build zone grows from 18 × 12 to **28 × 20 cells** (56 m deep, 40 m across). The castle stands in the **middle of the zone**, so there is room in front of it (toward the lane), behind it and on both flanks. The whole map is bigger: the field is 40 m across, and the lane between the bases widens from 12 m to about 16 m (tuned in data). The bases are wider than the lane, so armies funnel into it.
- Ground in front of the castle is exposed: enemies reach it first. Ground behind the castle is protected: attackers must pass the castle, which shoots, and whatever stands in front. Units produced behind the castle walk around it to the lane, so they arrive a little later. That is the trade: safety against tempo.
- Enemy units entering a base attack what is in their way and otherwise push toward the castle. Destroying the castle still ends the round, whatever else stands.

### 9.2 Fortifications

Fortifications use the same "place building" command. They give **no income** and count toward no supply bonus, so every wall is gold not spent on army or economy. Siege attacks (Trebuchet, Elder Walker and their specialisations) are the intended answer; fortifications must never make a base unbreakable.

| Kind | Highmark | Verdant Choir | Footprint | Rules |
|---|---|---|---|---|
| Wall | `palisade` → upgrade `stone_wall` (Stone) | `thorn_hedge` → upgrade `ironbark_hedge` (Sap) | 1 × 1 | Blocks enemy movement; own units pass through. Cheap, high HP, Fortified. Placed by dragging a line. Enemies with no open way attack the wall in their path. The Verdant hedge returns part of melee damage and slowly regrows |
| Tower | `watchtower` → `ballista_tower` *or* `brazier_tower` | `spitter_bloom` → `needle_bloom` *or* `miasma_bloom` | 1 × 1 | Shoots enemy units in range. Fits into a wall line. Upgrade branches: long-range single target (strong against large units) *or* area damage over time (strong against crowds) |
| Trap | `spike_trap` | `snare_roots` | 1 × 1 | Flat, walkable, hard to see. Triggers when enemies step on it: Highmark damages and slows; Verdant roots in place and damages. A few charges, then it is gone |
| Artillery | `mangonel` | `spore_mortar` | 2 × 2 | Very long range that reaches into the lane, slow, area damage, minimum range, cannot hit what is next to it. Costs the Tier 3 resource. Hard limit per player (proposal: 2) |
| Support | `war_camp` | `heartroot` | 2 × 2 | Aura. War Camp: own units nearby attack faster. Heartroot: own units and buildings nearby regenerate |

Limits (in data): towers and traps per player are capped so that defence cannot replace an army; walls are capped by count.

### 9.3 Specialisations of unit buildings

Every military building can be upgraded **once into one of two specialisations**. The choice is permanent for that building; a player can build the same building twice and specialise each differently. A specialised building spawns the specialised unit instead of the base unit and looks visibly different. Cost is roughly the building's price again; Tier 3 specialisations also cost the Tier 3 resource.

**Highmark Kingdom**

| Building (unit) | Specialisation A | Specialisation B |
|---|---|---|
| Barracks (Militia) | `pike_hall` → `pikeman`: long reach, bonus damage to Heavy, stops charges | `sword_hall` → `man_at_arms`: Heavy armor, much more HP, slower |
| Archery Range (Longbowman) | `crossbow_range` → `crossbowman`: slow, high damage, strong against Heavy | `fire_range` → `fire_archer`: burning arrows, damage over time, bonus against buildings |
| Stable (Knight) | `lancer_stable` → `lancer`: lighter and faster, can charge again after leaving a fight | `guard_stable` → `royal_guard`: very durable, charge stuns briefly |
| Monastery (Monk) | `abbey` → `abbot`: heals everyone around the target | `chapter_house` → `templar`: armored melee fighter with Magic damage, no healing |
| Siege Workshop (Trebuchet) | `ram_workshop` → `battering_ram`: melee siege, very durable, attacks only buildings | `ballista_workshop` → `ballista`: long-range bolt that pierces through a line of units |

**Verdant Choir**

| Building (unit) | Specialisation A | Specialisation B |
|---|---|---|
| Bramble Nest (Thornling) | `swarm_nest` → `briarling`: two small, fast ones per spawn | `ironthorn_nest` → `ironthorn`: tougher, returns 25% of melee damage |
| Pollen Spire (Seedcaster) | `spore_spire` → `sporecaster`: poison cloud that lingers | `needle_spire` → `needlecaster`: very long range, single target |
| Root Hollow (Mossback Treant) | `stoneroot_hollow` → `stonebark`: even tougher, enemies nearby prefer to attack it | `wildroot_hollow` → `ravager`: faster, hits harder, less HP |
| Moonpetal Shrine (Bloom Oracle) | `dawnpetal_shrine` → `dawn_oracle`: heal also shields the target | `duskpetal_shrine` → `dusk_oracle`: curses enemies so they take more damage, no healing |
| Ancient Seed (Elder Walker) | `worldroot_seed` → `colossus`: bigger, crushes walls and buildings faster | `grove_seed` → `grove_mother`: throws boulders from range and sprouts Thornlings while it lives |

**Upgrades belong to one building.** Every upgrade is bought at a specific building and affects only that building: a unit building's upgrades change only the units that this one building spawns from then on (units already on the field keep what they had). There is no research that improves all units of a kind at once. Two Barracks can therefore be developed differently.

Besides its specialisation, each unit building has three short upgrade tracks of up to three levels each (names per race in data):

| Track | Effect on units from this building |
|---|---|
| Weapons | More damage |
| Armor | More HP |
| Drill | The building spawns faster |

Higher levels cost more; the third level of a track also costs the Tier 3 resource. A building shows its levels (pips on its health bar, and a visibly richer model once it is specialised). The earlier Stone upgrades become building upgrades of this kind: Castle Walls stays an upgrade of the castle itself, Knight armor becomes the Stable's Armor track. Economy buildings keep their own upgrades (Market → Guild Hall).

Design rules for specialisations: each one must have a situation where it is the right choice and one where it is wrong; neither branch may be a plain upgrade over the other; the base unit stays worth building for its price.

### 9.4 Demolishing own buildings

- A player can demolish any of their own buildings except the castle. It is a third player command next to place and upgrade.
- The building disappears at once and its cells are free again. Its income, aura or supply link ends with it.
- Refund: **50%** of all gold spent on it (price plus upgrades), scaled by its current HP, so a building about to fall is worth little. A building still under construction refunds 75%. The Tier 3 resource is not refunded. All three values are data.

### 9.5 Units never block their own side

Reported from play: units jam when many of them stack up. Rule from now on:

- Units of the same side **never block each other's movement**. A unit that wants to move forward can always pass through or past its allies.
- Allies still spread out softly so that a group does not collapse into one point, but that push may only move a unit sideways or forward, never hold it back.
- Enemies still block each other: a front line holds, and units behind it wait or flow around to find a target.
- No unit may stand still for more than a few seconds while it has somewhere to go and no enemy in range. This is tested with crowds through narrow gaps and around the castle.

### 9.6 Last Resort (emergency power)

- Each player has an emergency power with **2 charges per round** (data; can be set per match instead).
- The player picks a point **inside their own build zone**. After a short warning (about 1 s, visible to both sides) every enemy unit within a large circle (proposal: 10 m radius) is destroyed. Own units and buildings are not harmed. Whether very large units are only heavily damaged instead of destroyed is a data switch, off by default.
- A short cooldown (proposal: 30 s) separates the two uses. Kills by Last Resort pay no bounty, so it saves a base but does not feed the economy.
- Presentation per race: Highmark **Signal Fire** (burning pitch rains down), Verdant Choir **Wrath of the Grove** (roots erupt). The AI uses it too, when its base is about to fall.

### 9.7 Area casters (the answer to massed ranged units)

Reported from play: once one side's living ranged units pass a critical mass, nothing can approach them and the round is decided. Besides spacing rules and the area damage in 9.2 and 9.3, each race gets a dedicated unit whose job is to break clumps.

| | Highmark Kingdom | Verdant Choir |
|---|---|---|
| Unit | `fire_slinger`: a soldier with a staff sling who lobs pots of burning pitch | `mire_caller`: a spirit that sings up a patch of choking, thorny mire |
| Building | `pitch_works` (Tier 2) | `mire_pool` (Tier 2) |
| Projectile | `fire_pot` | `mire_pod` |
| Field | Burning ground: damage over time | Mire: damage over time and slows |

Rules for both:

- **Outranges ordinary ranged units** (proposal: 13–14 m against the Longbowman's 10 m) and attacks slowly.
- **Aims at clumps, not at the nearest enemy:** it picks the point in range where its field covers the most enemy units. Against a front line with archers packed behind it, that point is usually the back line.
- The shot is lobbed at a point on the ground and leaves a **field** (proposal: 2.5 m radius, 4 s). Units can walk out of it. The damage is a fixed amount per second that ignores armor, so it is deadly to low-HP units (archers, casters, healers) and a scratch to Knights and Treants.
- **Fields do not stack:** a unit standing in several fields takes damage from one. Ten Fire Slingers must not become the new critical mass.
- Fragile, has a minimum range, and does nothing useful against a thin, spread-out enemy or against buildings. It is a counter-pick, wrong when the enemy fields heavy melee.
- Own units are not harmed by own fields.

The same clump-aiming rule is used by the artillery buildings in 9.2 (Mangonel, Spore Mortar) and by the Trebuchet when no building is in range. These two buildings get the three upgrade tracks; specialisations for them can follow later.

### 9.8 What this adds to the open questions

- Exact numbers for everything above; caps on fortifications.
- Whether traps are visible to the enemy (matters once there is multiplayer; against the AI they are simply not targeted).
- AI: when to fortify, when to specialise, and how to break a fortified base.
- Last Resort: charges per round or per match; whether giants are immune to the kill.
