# Lane Wars – Data files

All game values live in eight JSON files in `game/data`. The simulation reads nothing else, and no cost, stat, timer or size is written in C#. This page describes every file and field, then explains the values that the design document left open (TBD) and why they are what they are. How the values behave in play is in [BALANCE.md](BALANCE.md).

The JSON files are the source of truth. Where this page quotes a number, the file wins if they differ.

## 1. General rules

| Rule | Detail |
|---|---|
| Integers only | No decimals anywhere. `420.5` is rejected. |
| Time | Milliseconds, in fields ending in `Ms`. Must be a **multiple of 50** (one simulation tick). |
| Distance | Millimetres, in fields ending in `Mm`. 1 m = 1000. |
| Speed | Millimetres per second, in fields ending in `MmPerSec`. Must be a **multiple of 20** (a whole number of mm per tick). |
| Percent | Fields ending in `Pct`. 100 = unchanged, 150 = +50 %. |
| Ids | `snake_case`. A unit or building id is also the name of its model file, its sounds and its effects (ARCHITECTURE.md §4), so renaming one is an art change too. |
| Unknown fields | Rejected. A typo such as `"damge"` is reported, not ignored. |
| Comments | `//` and `/* */` comments and trailing commas are accepted. |
| Optional fields | Marked "optional" below with their default. Everything else is required. |

**Validation.** `GameData.Load` checks types, ranges, the multiples above and every cross-reference (unit ↔ building ↔ race ↔ upgrade ↔ AI opening). It collects **all** problems and reports each with file and field, for example:

```
units.json: units[knight].armor: unknown armor type 'plate'
buildings.json: buildings[stable].buildTimeMs: must be a multiple of 50 ms (one simulation tick), is 1234
```

Check the files without starting the game:

```
dotnet run --project src/LaneWars.AutoBattle -c Release -- --validate
```

## 2. Files and fields

### combat.json

| Field | Meaning |
|---|---|
| `attackTypes` | List of attack type ids (`normal`, `pierce`, `magic`, `siege`, `chaos`). |
| `armorTypes` | List of armor type ids (`light`, `medium`, `heavy`, `fortified`). |
| `matrix` | One object per attack type with one entry per armor type: damage in percent of base damage (0–1000). |
| `minimumDamage` | Optional, default 1. No hit deals less than this. |

The matrix is the one from GAME_DESIGN.md §2, unchanged.

### economy.json

| Field | Meaning |
|---|---|
| `startingGold` | Gold at the start of every round. |
| `baseIncome` | Gold per gold tick without any building. |
| `goldTickMs` | Time between gold payouts. |
| `incomeByTier` | Income a completed building adds, by tier: `[tier 1, tier 2, tier 3]`. The length of this list is the number of tiers. |
| `unitBountyByTier` | Gold for killing a unit, by its tier. Same length as `incomeByTier`. A unit may override it with its own `bounty`. |
| `buildingBountyPct` | Gold for destroying a building, in percent of its gold cost. A building may override it with `bounty`. |
| `buildingKillsPayBounty` | Optional, default `true`. Whether units killed by the castle's own attack pay their bounty to the castle's owner. |

### map.json

| Field | Meaning |
|---|---|
| `cellSizeMm` | Edge of one build cell. |
| `zoneCols`, `zoneRows` | Size of each player's build grid: columns along the lane, rows across it. The field is `zoneRows × cellSizeMm` wide. |
| `laneLengthMm` | Length of the open lane between the two build zones. Total length = `2 × zoneCols × cellSizeMm + laneLengthMm`. |
| `castleCell` | `{x, y}`: lowest cell of the castle's footprint in the player's own grid (x counts from the back edge). |
| `constructionStartHpPct` | Health of a construction site when it is placed, in percent of full health. It gains the rest while it is built. |
| `match.roundsToWin` | Round wins needed to win the match (2 = best of three). |
| `match.intermissionMs` | Pause between two rounds. |
| `match.roundTimeLimitMs` | A round this long is decided by castle health. 0 = no limit. |
| `steering.retargetMs` | How often a unit that already has a target looks for a better one. |
| `steering.separationPct` | How hard overlapping units push each other apart (0–200). |
| `steering.stuckMs` | How long a unit must be blocked by one of its own buildings before the fallback below. |
| `steering.passThroughMs` | Fallback: how long a completely walled-in unit may walk through buildings to get out. |
| `steering.spawnJitterMm` | Random sideways offset of the spawn point, so units of one building do not walk in a perfect line. At most half a cell. |
| `steering.laneHalfWidthMm` | Optional, default 0 (off). In the open lane, units without a target drift toward a band this far to either side of the centre line, so the armies meet instead of passing each other. |

### races.json

`races` is a list of:

| Field | Meaning |
|---|---|
| `id`, `name` | Race id and display name. |
| `castle` | Id of the race's castle building. |
| `specialResource` | `{id, name}` of the tier-3 resource (`stone` / Stone). |
| `growth` | Optional. `{matureAfterMs, youngIntervalPct, matureSpeedPct}`: buildings are "young" until `matureAfterMs` after completion and spawn with the interval multiplied by `youngIntervalPct`; afterwards they spawn at `matureSpeedPct` speed. For Verdant Choir's Rootgrowth (`180000, 140, 115`). Highmark has none. |

A race's buildings, units and upgrades are those whose `race` field names it. The build menu is its placeable buildings in file order.

### units.json

`units` is a list of:

| Field | Meaning |
|---|---|
| `id`, `name`, `race` | |
| `tier` | 1–3. Decides the default bounty. |
| `hp` | Health. |
| `armor` | Armor type id. |
| `moveSpeedMmPerSec` | Walking speed. |
| `radiusMm` | Body radius for separation, reach and splash. At most one cell. |
| `acquisitionRangeMm` | How far the unit sees enemies. Must be at least its longest attack range. |
| `attack` | Optional (a unit without one never fights). See below. |
| `abilities` | Optional list. See below. |
| `tags` | Optional list of free-form labels (`mechanical`, `clergy`) that abilities can refer to. |
| `bounty` | Optional, default from `unitBountyByTier`. |

`attack` (also used by buildings):

| Field | Meaning |
|---|---|
| `type` | Attack type id. |
| `damage` | Base damage per hit. |
| `intervalMs` | From the start of one attack to the start of the next. |
| `windupMs` | From the start of the attack to the hit (melee) or to the projectile leaving (ranged). Must be shorter than `intervalMs`. The unit stands still during the windup. |
| `rangeMm` | Reach, measured between the edges of the two bodies. |
| `rangeVsBuildingsMm` | Optional, default `rangeMm`. Reach against buildings, measured to the footprint. |
| `minRangeMm` | Optional, default 0. Units closer than this (centre to centre) cannot be attacked. Does not apply to buildings. |
| `splashRadiusMm`, `splashPct` | Optional, default 0 / 100. Enemy units within the radius of the impact take `splashPct` of the damage. Splash never hurts friends or buildings. |
| `targets` | Optional, `all` (default), `units` or `buildings`. |
| `prefersBuildings` | Optional, default false. Takes a building in sight before any unit. |
| `projectile` | Optional; without it the attack is melee. `{id, speedMmPerSec, homing, arcHeightMm}`. `id` names the projectile model and effects. `homing` (default true) follows the target; a non-homing projectile lands where the target stood when it was fired and needs a splash radius. `arcHeightMm` is visual only. |

`abilities` entries have a `type` and, optionally, an `id` (the key for effects and sounds; defaults to the type):

| `type` | Fields | Effect |
|---|---|---|
| `charge` | `damagePct`; optional `rechargeMs` (0 = once per life), `speedPct` (100–300) | The first hit deals `damagePct` damage. While the charge is ready and the unit runs at a target it moves at `speedPct`. The charge returns after `rechargeMs` without attacking or being hit. |
| `heal` | `amount`, `radiusMm`, `cooldownMs`; optional `maxTargets` (1–8, default 1), `castMs`, `includeSelf` (default false), `excludeTags` | Every `cooldownMs` heals up to `maxTargets` wounded allies in the radius by `amount`, most wounded first. The healer's own attack waits `castMs`. Units with one of the `excludeTags` are not healed. |
| `regeneration` | `amount`, `intervalMs`; optional `outOfCombatMs` (0 = also in combat) | Regains `amount` every `intervalMs` once it has not attacked or been hit for `outOfCombatMs`. |
| `reflect` | `pct`; optional `meleeOnly` (default true) | Returns `pct` of the damage of a direct hit to the attacker. |
| `death_burst` | `damage`, `radiusMm`, `attackType` | Damages enemy units around it when it dies. |

Highmark uses `charge` and `heal`. The other three exist, with tests, for the next races (Thornling, Mossback Treant, Slag Brute). A new mechanic is one small class with the hooks it needs (`on spawn`, `each tick`, `modify attack`, `on hit`, `on damaged`, `on death`) and one line in the ability registry.

### buildings.json

`buildings` is a list of:

| Field | Meaning |
|---|---|
| `id`, `name`, `race` | |
| `category` | `military` (spawns units), `economy`, `support` or `castle`. Used by the build menu and the AI. |
| `tier` | 1–3; optional for castles (default 0 = no income). Decides the default income. |
| `cost` | `{gold, special, goldIncreasePerOwned}`. `special` (optional) is the amount of the race's special resource. `goldIncreasePerOwned` (optional) is added once for every building of this type the player already owns (Market: 25). Optional for castles. |
| `buildTimeMs` | Construction time. Optional for castles. |
| `hp`, `armor` | Health and armor type. |
| `footprint` | `{w, h}` in cells (w along the lane, h across). |
| `spawns` | `{unit, intervalMs}`. Required for `military`. |
| `income` | Optional, default `incomeByTier[tier]`. Gold per gold tick while the building is complete. |
| `produces` | Optional. `{amount, intervalMs, storageCap, requiresMature}`: makes `amount` of the special resource every `intervalMs`. Each completed producer adds `storageCap` (optional) to the player's store limit; production waits while the store is full. `requiresMature` (optional) is for races with growth. |
| `link` | Optional. `{requires, rangeMm}`: the building only works while a working building of type `requires` stands within `rangeMm`, centre to centre. Chains are allowed (Bakery → Mill → Farm). |
| `aura` | Optional. `{radiusMm, spawnSpeedPct, affects}`: while the building works, the owner's buildings whose centre is within `radiusMm` spawn at `spawnSpeedPct` speed. `affects` is `military` (default) or `all`. Auras of the same building type do not stack; auras of different types multiply. |
| `attack` | Optional, same fields as a unit's attack. Must have a projectile and cannot target buildings. |
| `placeable` | Optional, default true (false for castles). False for buildings that only exist as an upgrade (Guild Hall). |
| `bounty` | Optional, default `cost.gold × buildingBountyPct / 100`. |

### upgrades.json

`upgrades` is a list of:

| Field | Meaning |
|---|---|
| `id`, `name`, `race` | |
| `kind` | `morph`: turns one building into another type (Market → Guild Hall). `research`: a permanent bonus for the player. |
| `at` | The building type the upgrade is bought at. |
| `morphTo` | Morph only: the new building type. Same footprint as `at`. |
| `cost` | `{gold, special}`. |
| `timeMs` | How long the building works on it. |
| `maxLevel` | Research only, optional, default 1. Each level costs the same and adds the effects again. |
| `effects` | Research only. List of `{target, stat, value}`. `target` is a unit id, a building id or `all_buildings`. `stat` is `hpPct`, `damagePct`, `damageTakenPct`, `moveSpeedPct` or `rangePct` (the last two for units only). `value` is in percentage points per level (20 = +20 %, −12 = −12 %). |

Upgrades are lost at the end of a round. A research is lost if its building is destroyed while working on it.

### ai.json

| Field | Meaning |
|---|---|
| `placement.corridorRows` | Rows the AI never builds on, so units always have a road out of the base. |
| `placement.economyColumn`, `supportColumn`, `militaryColumn` | The column each kind of building is placed closest to. |
| `openings` | List of `{id, name, race, build}`: a fixed build order the AI follows before it decides freely. |
| `difficulties` | List of difficulty levels, below. |

Per difficulty:

| Field | Meaning |
|---|---|
| `id`, `name` | `easy`, `medium`, `hard`. |
| `thinkIntervalMs` | Time between two decisions. |
| `idlePct` | Chance to skip a decision. |
| `mistakePct` | Chance to take any affordable option instead of the best one. |
| `counterPickPct` | How strongly the combat matrix against the enemy's army (units and spawners) steers the choice of military building. 0 = ignores it. |
| `diversityPct` | How strongly a building type the AI already owns many of is marked down. |
| `tierBonusPct` | Score bonus per tier above 1. |
| `economySharePct` | Largest share of all gold spent that may go into income buildings. |
| `maxEconomyBuildings` | Most income buildings it places. |
| `economyUntilMs` | Round time after which it buys no more income buildings (they would not pay back). |
| `healerSharePct` | Share of its spawners that should be healer buildings. 0 = none. |
| `saveHorizonMs` | Longest time it saves for an option it cannot pay yet. |
| `impatiencePct` | Score an option loses for every gold tick of waiting, in percent. Makes the AI buy cheap things while it is poor and save once it is rich. |
| `threatPct` | Enemy army value in percent of its own at which it drops everything but military. |
| `usesSupplyChain`, `supplyChainAtMilitary` | Optional. Builds the Bread chain once it owns this many military buildings. |
| `usesSpecialResource`, `producerAtMilitary` | Optional. Builds a Quarry at this many military buildings and spends Stone. |
| `usesUpgrades`, `usesMorphs` | Optional. Buys research; upgrades Markets. |
| `openings` | Optional list of `{id, weight}` to draw the opening from. |

No field gives an AI gold, information or speed a player does not have. The levels differ only in how often they decide, how often they decide badly and which parts of the game they use.

## 3. The values and why

Fixed by GAME_DESIGN.md and only copied into the files: the combat matrix, 200 starting gold, +10 per 10 s, income +2/+4/+6 by tier, all building costs, the Market's +8 and +25, the Guild Hall's 250 gold and +15, the Quarry's 1 Stone per 45 s and store of 5, the Bread bonus of 20 %, attack and armor types of every unit, the Knight's double-damage charge. Everything below was open.

### Map

| Value | Chosen | Why |
|---|---|---|
| Cell size | 2 m | Orchestrator decision: the building models are made for 2 m cells (a 2×2 building is about 3.7 m wide, the 4×4 castle about 8 m). It was 2.5 m earlier in this stage; zone size, lane length, castle cell, the Bread ranges and the AI's rows and columns in `ai.json` were set again for 2 m, and all balance numbers are from after the change. |
| Footprints | Castle 4×4, every other building 2×2 | One size keeps placement readable and every slot equal; the castle is the landmark. Two cells also leave a one-cell road when a row is skipped. |
| Build zone | 18 × 12 cells = 36 m × 24 m | Room for about 50 buildings beside the castle. A full late game uses 30–40, so space is a soft limit that makes placement matter without ending the game by running out. |
| Lane | 68 m, total field 140 m × 24 m | A Militia needs about 23 s to cross the open lane and about 40 s from its Barracks to the enemy castle. Long enough that reinforcements arrive in waves and a won fight is not instantly a won round; short enough that the first clash happens before the one-minute mark. 24 m width lets two dozen units fight side by side, so numbers matter but flanks exist. |
| Castle position | Cells (0,4)–(3,7): at the back edge, on the centre line | Everything the player builds is in front of or beside the castle and under its cover. |
| Lane band | ±6 m | Units from the outer rows drift toward the middle, otherwise armies from opposite edges walk past each other. |
| Construction start health | 20 % | A site under attack is vulnerable but not free. |
| Round time limit | 25 min | A safety net against stalemates only; about 0.2 % of rounds between equal AIs reach it. |
| Intermission | 8 s | Time for the score screen. |

### Castle

| Value | Chosen | Why |
|---|---|---|
| Health | 24,000 | An army that has won the field (say 60 units) needs 40–60 s to bring it down. That is long enough for the defender's next wave and the castle's own attack to matter, short enough that a decided round ends. |
| Does it shoot? | **Yes**: a volley every 1.7 s, 70 Chaos damage to every enemy unit within 3.5 m of the target, range 17 m from the walls, units only | See below. |

The castle's attack is the single most important tuning value in the game, so here is the reasoning in full. Fights in the lane are winner-take-all: the side that wins a clash keeps most of its units, collects the bounties and meets the loser's next units one at a time. Without a defender's advantage, the first clash around 1:30 decides the round, a pure army opening always beats an economy opening, and nothing built after minute three matters. The castle is where the design can put that advantage:

- **It shoots**, so an attacker pays for standing in the base.
- **Chaos damage** (100 % against every armor) keeps it neutral: it should slow every army equally, not favour a unit type.
- **Area damage** makes its effect grow with the size of the attacking group. A single-target castle either stops small early groups completely or does nothing against large ones; there was no value in between (see the sweep in BALANCE.md).
- **17 m range** covers the back two thirds of the build zone. Buildings placed near the castle are protected, buildings at the front are not: that is a placement decision for the player.
- **Units only**, so the Trebuchet (28 m against buildings) out-ranges it and has its job: breaking a castle that the rest of the army cannot approach.

Damage 70 is the value at which the army-first and the economy-first opening win equally often between two Hard AIs (49.8 % and 47.5 % for army first in two separate batches of 1,000 rounds; BALANCE.md §4). The result is very sensitive: 60 damage gives army first 35 %, and with an earlier version of the AI the balance point was at 60 and the effect ran the other way. Treat 70 as "balanced for these units and these AIs", and re-run the opening batch after any change to unit stats or to `ai.json`.

### Units

Stats were set from a simple budget and then corrected with the auto-battle tool.

| Unit | HP | Damage / period | Range | Speed | Spawn | Notes |
|---|---|---|---|---|---|---|
| Militia | 420 | 22 Normal / 1.6 s | melee | 3.0 m/s | 15 s | The baseline. Per gold the toughest unit in the game: it is the wall. |
| Longbowman | 230 | 24 Pierce / 2.0 s | 10 m | 3.0 m/s | 16 s | Half the health of a Militia, hits from behind the wall. Pierce is weak against Medium and Heavy, strong against Light. |
| Knight | 1,500 | 70 Normal / 1.7 s, first hit ×2 | melee | 4.6 m/s (6.0 while charging) | 19 s | Costs as much as three Barracks, so it must be worth three Militia streams against the right enemy: Normal deals 150 % to Militia. The charge returns after 6 s out of combat, so it is used once per fight. |
| Monk | 320 | 14 Magic / 2.1 s | 7.5 m | 2.8 m/s | 16 s | Heals 24 health to the three most wounded soldiers within 6.5 m every 2 s. Does not heal siege engines or other Monks (no self-sustaining Monk balls). Slightly slower than the infantry so it ends up behind it. |
| Trebuchet | 800 | 220 Siege / 6.2 s, splash 2.2 m at 50 % | 16 m, **28 m vs buildings**, not within 6 m | 1.6 m/s | 32 s | Takes buildings first. Its boulder does not home: it lands where the target stood. |

- The first version had the Knight at 1,100 health and 58 damage. In fixed-composition matches every army containing Stables lost to Barracks + Archery Range at equal gold, so no AI and no player had a reason to leave tier 1. At 1,650 / 75 pure Stables beat nearly everything. At 1,500 / 70 no composition beats all others: Barracks + Archery Range beats pure Stables, which beat Barracks + Stable, which beats Barracks + Archery Range (BALANCE.md §3).
- Attack periods include the windup. A Militia swings for 0.4 s and then waits 1.2 s.
- Bounties are 3 / 6 / 10 gold for tier 1 / 2 / 3, inside the design's "roughly 2–10". Buildings pay 20 % of their gold cost. Castle kills pay the bounty too, which gives a defender under siege some gold to come back with.

### Buildings

| Building | Build time | HP | Why |
|---|---|---|---|
| Barracks | 10 s | 2,600 | Tier 1 is up before the first clash. |
| Archery Range | 12 s | 2,400 | |
| Stable | 18 s | 3,400 | Higher tiers take longer and are sturdier: losing one hurts. |
| Monastery | 18 s | 3,000 | |
| Siege Workshop | 25 s | 4,000 | |
| Market | 12 s | 2,000 | +8 gold per 10 s in total (it does not get the tier-1 income on top). The first pays its 150 gold back 3:20 after it is placed. Each further Market costs 25 more: the fourth (225 gold) needs almost five minutes. |
| Guild Hall | 15 s upgrade | 3,000 | +7 over the Market for 250 gold: a late-game sink that pays back after six minutes. |
| Quarry | 12 s | 2,200 | |
| Farm / Mill / Bakery | 8 / 10 / 10 s | 1,400 / 1,600 / 1,800 | Cheap and fragile: the chain is worth attacking. |

- **Building health** is high compared with units on purpose. An army in the enemy base should need time to dismantle it; at the first values (900 health) one won fight erased a base in seconds.
- **Income is granted when the building is complete**, not when it is placed. The design says "every building placed adds income"; paying it for a construction site that may never finish would reward placing buildings into a lost base.
- **Bread link range: 6 m** centre to centre. Buildings are 4 m wide, so a link reaches a direct or diagonal neighbour and nothing further: "placed near each other" means next to each other.
- **Bakery range: 10 m** from its centre to the centre of the military building. That covers the Bakery's neighbours two buildings deep, 8–10 spawners when the base is built around it. The chain costs 240 gold, as much as three Barracks; +20 % on eight spawners is 1.6 spawners plus the +6 income of its three buildings. It pays from about eight covered spawners on, which makes it a mid-game investment and makes the placement preview matter.
- **Several Bakeries do not stack** on one building; a second chain is for a second cluster.

### Stone upgrades

| Upgrade | At | Cost | Levels | Effect per level | Why |
|---|---|---|---|---|---|
| Castle Walls | Castle | 100 gold + 2 Stone | 3 | Castle health +20 % | The design's own example. A defensive sink for a player who is being pushed. |
| Knight Armor | Stable | 150 gold + 2 Stone | 2 | Knights take 12 % less damage | The design's other example. |
| Tempered Spears | Barracks | 100 gold + 1 Stone | 2 | Militia damage +15 % | Keeps tier 1 useful late, at a Stone price. |
| Bodkin Arrows | Archery Range | 100 gold + 1 Stone | 2 | Longbowman damage +15 % | |
| Masonry | Quarry | 150 gold + 2 Stone | 1 | All buildings' health +20 % | |

A small set on purpose. One Quarry yields a Stone every 45 s, so a Trebuchet workshop (2 Stone) competes with two or three upgrades for the first three minutes of a Quarry's life. Upgrades take 15–20 s and apply to units already on the field.

### AI

| | Easy | Medium | Hard |
|---|---|---|---|
| Decides every | 10 s, skips 50 % | 2 s, skips 10 % | 1 s |
| Random picks | 40 % | 10 % | never |
| Counter-picks with the combat matrix | no | half weight | full weight |
| Saves for better buildings | never | up to 30 s | up to 60 s |
| Income buildings | 1 Market | 2 | 3, and Guild Halls |
| Bread chain | no | from 12 military buildings | from 10 |
| Stone | no | Quarry, Trebuchets | Quarry, Trebuchets, upgrades |
| Monasteries | up to 10 % of its spawners | up to 10 % | up to 10 %, but in practice rarely: Stables score higher |
| Prefers higher tiers | no | no | yes: a tier-2 building scores double |
| Opening | army first | any of the three | any of the three |

- **Easy** is beatable because it is slow, not because it is handicapped: it decides every 10 s and skips half of those turns, so late in a round it cannot spend its income, and it ignores what the enemy builds. A fixed build order with one Market beats it in about four rounds of five (BALANCE.md §5).
- **Hard is the strongest of the three, but it is not yet hard for a person.** A simple fixed build order beats it in about 60 % of rounds; see BALANCE.md §6.
- **Hard does not cheat.** It has the same gold, sees the same state and follows the same rules; a test compares every difficulty's gold and income with the public rules throughout a match.
- The values were found by switching features on one at a time against a reference AI (BALANCE.md §5). Two lessons are built in: the AI buys what it can afford while its income is small (`impatiencePct`), and it stops buying Markets after five minutes.
- Openings are three buildings long and cost about the same (270–340 gold). "Army first" is Barracks, Archery Range, Barracks; "Economy first" is Market, Barracks, Archery Range; "Balanced" puts the Market second.
