# Lane Wars – Simulation API

How to use `LaneWars.Sim` from the Godot client or any other C# program. This page is written for an engineer who has not read the simulation code. Data files are described in [DATA.md](DATA.md), balance findings in [BALANCE.md](BALANCE.md).

The simulation is a plain .NET 8 class library (`src/LaneWars.Sim/LaneWars.Sim.csproj`) with no dependencies and no Godot reference. Everything public lives in the namespace `LaneWars.Sim`. It never reads files, clocks or threads by itself: you give it the JSON text, you call `Step()`.

## 1. Sixty-second tour

```csharp
using LaneWars.Sim;

// 1. Load the data (once per program). Throws GameDataException listing every problem.
GameData data = GameData.LoadFromDirectory("game/data");

// 2. Create a match: human on the left, built-in AI on the right.
var match = new Match(data, new MatchConfig
{
    Seed = 42,
    Player0 = new PlayerConfig("highmark"),
    Player1 = new PlayerConfig("highmark", "medium"),
});

// 3. Give orders. The result says at once whether the order can work.
CommandResult result = match.Enqueue(new PlaceBuildingCommand(0, "barracks", new Cell(8, 2)));
Console.WriteLine(result); // Ok

// 4. Step the match 20 times per second of game time and read what happened.
for (int tick = 0; tick < 60 * SimTime.TicksPerSecond; tick++)
{
    match.Step();
    foreach (var e in match.Events.BuildingCompleted)
        Console.WriteLine($"{match.Tick}: player {e.Player} finished a {e.Type.Name}");
    foreach (var e in match.Events.UnitSpawned)
        Console.WriteLine($"{match.Tick}: {e.Type.Id} #{e.UnitId} appears at {e.X / 1000.0:0.0} m, {e.Y / 1000.0:0.0} m");
}

Console.WriteLine($"Gold: {match.Players[0].Gold}, units on the field: {match.Units.Count}");
```

This exact code runs as a test (`DocExampleTests`), so it stays true.

In Godot, read the files yourself and pass the text:

```csharp
var files = new Dictionary<string, string>();
foreach (string name in GameData.FileNames)   // "units.json", "buildings.json", …
    files[name] = Godot.FileAccess.GetFileAsString("res://data/" + name);
GameData data = GameData.Load(files);
```

## 2. Units and conventions

| Topic | Convention |
|---|---|
| Time | The simulation runs at a fixed **20 ticks per second** (`SimTime.TicksPerSecond`, 50 ms per tick). Every duration in the API is in **ticks**. |
| Distance | Integers in **millimetres**. 1 m = 1000. |
| Speed | Millimetres **per tick** (a Militia with 3 m/s has `MoveSpeed == 150`). |
| Percentages | Integers, 100 = neutral (150 = 150 %). |
| Axes | **X runs along the lane**, from player 0's back edge (X = 0) to player 1's back edge (X = `map.LengthMm`). **Y runs across the lane**, 0 to `map.WidthMm`. In Godot: sim X → world X, sim Y → world Z, up is world Y, 1000 mm = 1 unit. |
| Players | `0` defends the low-X end and walks toward +X. `1` defends the high-X end and walks toward −X. `MapDef.Forward(player)` is +1 or −1. |
| Ids | Every unit, building and projectile has an `int Id` that is unique within the match, never reused (also not in a later round) and shared between the three kinds: an id names exactly one thing. `0` means "none". |
| Type ids | `Def.Id` of a unit or building (`militia`, `siege_workshop`, …) is the join key for models, sounds and effects, as fixed in ARCHITECTURE.md §4. Projectiles and abilities also carry an `Id` (`arrow`, `boulder`, `holy_bolt`, `charge`, `heal`). |
| Floats | The simulation uses none. Convert to `float` only on the client side. |

### The battlefield

```
 X = 0                                                                       X = LengthMm
 ┌────────────────────┬───────────────────────────────────┬────────────────────┐  Y = 0
 │ build zone of      │                                   │      build zone of │
 │ player 0           │            open lane              │           player 1 │
 │ [castle]           │                                   │           [castle] │
 │                    │                                   │                    │
 └────────────────────┴───────────────────────────────────┴────────────────────┘  Y = WidthMm
   ZoneCols × ZoneRows        LaneLengthMm                    ZoneCols × ZoneRows
   cells of CellSizeMm
```

All sizes come from `data.Map` (`MapDef`): `CellSizeMm`, `ZoneCols`, `ZoneRows`, `LaneLengthMm`, `ZoneDepthMm`, `LengthMm`, `WidthMm`, `CastleCell`. Do not hard-code any of them.

### Build cells are player-local

A `Cell(X, Y)` is a position in a player's **own** build grid. `Cell.X` counts columns from that player's own back edge toward the enemy; `Cell.Y` counts rows across the lane and equals world Y / cell size for both players. So `Cell(8, 2)` is "nine columns in front of my back wall" for either player, and the two build zones mirror each other. A building is placed by the cell of its **lowest corner** (smallest X and Y); its footprint is `FootprintW × FootprintH` cells from there.

`MapDef` converts for you:

| Method | Use |
|---|---|
| `FootprintCenterX(player, cell, width)`, `FootprintCenterY(cell, height)` | World position of the centre of a footprint. Where to draw a placement ghost. |
| `WorldToFootprintCell(player, x, y, width, height)` | The cell to place at so the footprint is centred on a world position. What a placement cursor needs. |
| `WorldToCell(player, x, y)` | The cell that contains a world position (may lie outside the zone). |
| `IsCellInZone(cell, width, height)` | Whether a footprint lies inside the build zone. |
| `IsInZone(player, x)` | Whether a world X lies inside that player's build zone. |
| `MirrorX(player, x)` | World X ↔ distance from the player's own back edge. |

## 3. Loading data

| Member | Meaning |
|---|---|
| `GameData.FileNames` | The eight file names the loader expects. |
| `GameData.Load(IReadOnlyDictionary<string,string> jsonByFileName)` | Parses and validates. Throws `GameDataException` if anything is wrong. |
| `GameData.TryLoad(files, out data, out problems)` | Same, returns `false` and the list of problems instead of throwing. |
| `GameData.LoadFromDirectory(dir)`, `GameData.ReadDirectory(dir)` | Convenience for tools and tests that read from disk. |
| `GameDataException.Problems` | Every problem as `DataProblem(File, Field, Message)`, e.g. `units.json: units[knight].armor: unknown armor type 'plate'`. All problems are reported, not only the first. |

`GameData` is immutable and may be shared between matches and threads. Its contents:

| Property | Type | Contents |
|---|---|---|
| `Races` | `RaceDef` | `Id`, `Name`, `Castle`, `SpecialResourceId` / `Name` (Stone), `BuildMenu` (placeable buildings in menu order), `Buildings`, `Units`, `Upgrades`, `Growth` (null for Highmark) |
| `Buildings` | `BuildingDef` | `Id`, `Name`, `Tier`, `Category` (Military, Economy, Support, Castle), `GoldCost`, `SpecialCost`, `GoldCostIncreasePerOwned`, `BuildTicks`, `Hp`, `FootprintW/H`, `Spawns` (unit) and `SpawnIntervalTicks`, `Income`, `Produces`, `Link`, `Aura` (`RadiusMm` for the range preview), `Attack`, `Placeable`, `Bounty`, `Upgrades` |
| `Units` | `UnitDef` | `Id`, `Name`, `Tier`, `Hp`, `ArmorTypeId`, `MoveSpeed`, `RadiusMm`, `AcquisitionRangeMm`, `Attack` (`AttackDef`), `Abilities`, `Tags`, `Bounty`, `SpawnedBy` |
| `Upgrades` | `UpgradeDef` | `Id`, `Name`, `Kind` (Morph or Research), `At` (building type it is bought at), `MorphTo`, `GoldCost`, `SpecialCost`, `Ticks`, `MaxLevel`, `Effects` |
| `Combat` | `CombatDef` | `AttackTypes`, `ArmorTypes`, `DamagePct(attackType, armorType)` |
| `Economy` | `EconomyDef` | `StartingGold`, `BaseIncome`, `GoldTickInterval`, `IncomeForTier`, `UnitBountyForTier` |
| `Map` | `MapDef` | Geometry (above), `RoundsToWin`, `IntermissionTicks`, `RoundTimeLimitTicks` |
| `Ai` | `AiDef` | `Difficulties` (`Id`, `Name`) and `Openings` for menus |

`FindRace/FindUnit/FindBuilding/FindUpgrade(id)` return null for an unknown id; the `Get…` variants throw.

`AttackDef`: `AttackTypeId`, `Damage`, `IntervalTicks` (start of one attack to the start of the next), `WindupTicks` (start of the attack to the hit or to the projectile leaving), `RangeMm`, `RangeVsBuildingsMm`, `MinRangeMm`, `SplashRadiusMm`, `SplashPct`, `Targets`, `PrefersBuildings`, `Projectile` (null = melee; otherwise `Id`, `Speed`, `Homing`, `ArcHeightMm`), `IsMelee`.

Abilities are subclasses of `AbilityDef` with `Type` (the mechanic) and `Id` (the key for effects, defaults to the type): `ChargeAbility` (`DamagePct`, `RechargeTicks`, `SpeedPct`), `HealAbility` (`Amount`, `RadiusMm`, `CooldownTicks`, `MaxTargets`, `CastTicks`), `RegenerationAbility`, `ReflectAbility`, `DeathBurstAbility`.

## 4. A match

```csharp
var match = new Match(data, new MatchConfig
{
    Seed = 12345,                                   // same seed + same commands = same match
    Player0 = new PlayerConfig("highmark"),         // human: no AI
    Player1 = new PlayerConfig("highmark", "hard"), // built-in AI: "easy", "medium" or "hard"
    RoundsToWin = null,                             // null = map.json (2 = best of three)
});
```

`PlayerConfig` also takes `AiOpeningId` (force one opening from ai.json, for balancing) and `Controller` (your own `IAiController`, section 9). The constructor throws `ArgumentException` for an unknown race, difficulty or opening.

| Member | Meaning |
|---|---|
| `Step()` | Advances one tick. Call it from a fixed-step accumulator (section 8). |
| `Tick` | Ticks stepped since the match was created. Commands are scheduled against this clock. It also runs during intermissions. |
| `Round`, `RoundTick` | Current round (from 1) and ticks played in it. Unit timestamps (`SpawnTick`, `AttackStartTick`, …) are round ticks. |
| `Phase` | `Playing`, `Intermission` (a round just ended, the field is frozen) or `MatchOver`. |
| `IntermissionTicksLeft` | Countdown to the next round. |
| `RoundsToWin`, `Winner`, `LastRoundWinner`, `LastRoundEndReason` | Series state. `Winner` is −1 until the match is decided. |
| `Players`, `Units`, `Buildings`, `Projectiles` | Read-only state, section 6. |
| `Events` | What happened in the last tick, section 7. |
| `TicksToNextGoldTick` | For the income countdown in the HUD. |
| `Enqueue`, `CanPlace`, `CanUpgrade` | Commands, section 5. |
| `Checksum()` | 64-bit hash of the whole state, section 10. |
| `Debug` | Development helpers, section 11. |

### Rounds

- A round ends in the tick a castle is destroyed (`RoundEndReason.CastleDestroyed`) or when `map.RoundTimeLimitTicks` is reached; then the castle with the higher share of health left wins (`TimeLimit`).
- After a round the match is in `Intermission` for `map.IntermissionTicks`. Nothing moves, `RoundTick` stands still, commands are refused with `RoundNotRunning`. The state of the finished round stays readable (for the score screen), including the destroyed castle in `Players[p].Castle`.
- The next round starts from scratch: no units, no buildings but two fresh castles, starting gold, no Stone, no upgrades, new `PlayerStats`. Only `RoundsWon` carries over. `RoundStarted` and two `BuildingPlaced` / `BuildingCompleted` events (the castles) are raised.
- When a player reaches `RoundsToWin`, the phase becomes `MatchOver`, `MatchEnded` is raised once and `Step()` does nothing from then on.

**The constructor already starts round 1**, so `Events` holds `RoundStarted` and the castles' `BuildingPlaced` / `BuildingCompleted` before the first `Step()`. Read the events once right after creating the match, or build your castle views from `match.Buildings`.

### What one `Step()` does, in order

1. clears `Events`; 2. lets AI controllers think; 3. applies due commands (sorted by tick, then player); 4. pays gold on a gold tick; 5. buildings: construction, upgrades, Stone, spawning, castle attacks; 6. units: abilities, targeting, attacks, movement; 7. projectiles; 8. removes the dead; 9. checks the end of the round.

## 5. Commands

Commands are the only way to change a match.

```csharp
match.Enqueue(new PlaceBuildingCommand(player, "archery_range", new Cell(6, 4)));
match.Enqueue(new UpgradeBuildingCommand(player, marketBuilding.Id, "guild_hall_upgrade"));
```

| Command | Fields | Effect |
|---|---|---|
| `PlaceBuildingCommand` | `Player`, `BuildingTypeId`, `Cell` | Pays the cost and starts a construction site. |
| `UpgradeBuildingCommand` | `Player`, `BuildingId` (entity id), `UpgradeId` | Pays the cost and starts the upgrade at that building: either a **morph** (Market → Guild Hall, same building id, `Building.Def` changes when it finishes) or a **research** (a permanent bonus for the player, bought at the building type named in `UpgradeDef.At`, e.g. Castle Walls at the castle). |

`Enqueue` never throws. It returns a `CommandResult`:

- A command without `ApplyTick` (the default, 0) is checked against the current state at once. If the result is not `Ok`, nothing was queued and the value is the reason. If it is `Ok`, the command takes effect during the next `Step()`.
- A command with `ApplyTick = n` in the future (lockstep) is applied in the step that makes `match.Tick == n`. Only its ids are checked when it is queued.
- Every command is checked again in the tick it applies. If it fails then (the gold was spent by an earlier command, the cell was taken), a `CommandRejected` event carries the command and the reason.
- Commands due in the same tick apply in a fixed order: by `ApplyTick`, then player 0 before player 1; one player's own commands keep the order they were queued in. The order in which the two players' commands arrive does not matter.
- Commands still waiting when a round ends are dropped with `CommandRejected(RoundNotRunning)`.

For the placement preview and for greying out buttons, ask without queuing:

```csharp
CommandResult r = match.CanPlace(player, "stable", cell);      // also takes a BuildingDef
CommandResult u = match.CanUpgrade(player, building.Id, "knight_armor");
int price = match.Players[player].GetGoldCost(data.GetBuilding("market")); // includes the rising Market price
```

`CanPlace` checks in a fixed order: ids, build zone, free cells, gold, special resource. So `NotEnoughGold` and `NotEnoughSpecialResource` mean "the spot itself is fine" – draw the ghost as valid-but-unaffordable.

| `CommandResult` | Meaning |
|---|---|
| `Ok` | Accepted. |
| `InvalidPlayer` | Player is not 0 or 1. |
| `RoundNotRunning` | Intermission or match over. |
| `UnknownBuildingType` | No such building id. |
| `WrongRace` | The building belongs to another race. |
| `NotPlaceable` | Castles and upgrade-only buildings (Guild Hall) cannot be placed. |
| `OutsideBuildZone` | Part of the footprint is outside the player's grid. |
| `CellOccupied` | Part of the footprint is taken by another building (construction sites count). Units never block placement. |
| `NotEnoughGold`, `NotEnoughSpecialResource` | Cannot pay. |
| `UnknownBuilding` | No living building with that entity id. |
| `NotYourBuilding` | It belongs to the other player. |
| `UpgradeNotAvailableHere` | This building type does not offer the upgrade (`BuildingDef.Upgrades` lists what it offers). |
| `BuildingNotComplete` | Still under construction. |
| `UnknownUpgrade` | No such upgrade id. |
| `UpgradeAtMaxLevel` | The research is at `MaxLevel`. |
| `BuildingBusy` | The building is already working on an upgrade. |
| `UpgradeInProgress` | Another of the player's buildings is researching the same upgrade. |
| `UnknownCommand` | `null` or a command type the simulation does not know. |

There is no cancel, sell or repair command.

## 6. State

All state objects are read-only for the client. `Units`, `Buildings` and `Projectiles` are `EntityList<T>`: sorted by id, `Count`, indexer, allocation-free `foreach`, `TryGet(id, out entity)` and `Find(id)` (binary search). The lists change on every step: keep **ids**, not indices, and keep your own `Dictionary<int, View>`.

An entity is in its list from the tick it appears until the tick it dies. **The dead are removed in the same step**, so after `Step()` a dead unit is no longer in `Units`; its `UnitDied` event carries everything needed to play the death (id, type, position, killer). Objects you still hold stay valid as objects (`IsAlive == false`).

### `PlayerState` (`match.Players[0..1]`)

| Member | Meaning |
|---|---|
| `Index`, `Race` | 0 or 1; the `RaceDef`. |
| `Gold`, `Income` | Current gold and what the next gold tick pays (base income + completed buildings). |
| `Special`, `SpecialCap` | Amount of the race's special resource (**the stored Stone**) and the storage limit (5 per completed Quarry; 0 = no Quarry). Stone belongs to the player, not to a single Quarry. |
| `Castle` | The player's castle `Building`. |
| `RoundsWon` | Series score. |
| `GetGoldCost(buildingDef)` | Current price including the rising Market cost. |
| `GetOwnedCount(buildingDef)` | Standing buildings placed as that type. |
| `GetUpgradeLevel(upgradeDef)` | Completed research levels. |
| `Stats` | `PlayerStats` of the current round: `GoldEarned`, `GoldFromBounties`, `GoldSpent`, `UnitsSpawned`, `UnitsLost`, `UnitsKilled`, `BuildingsPlaced`, `BuildingsLost`, `BuildingsDestroyed`, `DamageDealt`, `DamageToCastle`, `HealingDone`, and per type `GetSpawned/GetKills/GetDamage/GetBuildingDamage/GetHealing(unitDef)`, `GetPlaced/GetGoldSpent(buildingDef)`, `GetUpgradesBought(upgradeDef)`. |

### `Unit`

| Member | Meaning |
|---|---|
| `Id`, `Player`, `Def` | Entity id, owner, type (`Def.Id` is the model name). |
| `X`, `Y` | Position after the last tick, mm. |
| `PrevX`, `PrevY` | Position before the last tick. Interpolate between the two (section 8). A unit that just spawned has `Prev == current`. |
| `FacingX`, `FacingY` | Direction it looks in: toward its target while fighting, along its movement while walking. Not normalised, never (0, 0). Use `atan2`. |
| `Hp`, `MaxHp`, `IsAlive` | Health. `MaxHp` includes upgrades. |
| `Action` | `Moving`, `Attacking` (inside the windup of an attack) or `Idle` (in range, waiting for the next attack; or nothing to do). |
| `AttackStartTick` | `RoundTick` at which the latest attack started, −1 before the first. |
| `TargetId`, `TargetIsBuilding` | What it is attacking or chasing, 0 if nothing. Look the position up in `Units` / `Buildings`. |
| `AbilityReady` | True while a one-shot ability (the Knight's charge) is ready. |
| `IsCharging` | True while it runs at a target with the charge ready (it moves faster). |
| `CastStartTick` | `RoundTick` at which it last used an active ability (the Monk's heal), −1 if never. |
| `SpawnTick` | `RoundTick` at which it appeared. |

**Choosing an animation**

| Situation | How to tell | Timing |
|---|---|---|
| Walking | `Action == Moving` | Scale playback by the distance actually covered, `(X−PrevX, Y−PrevY)` per tick, against the stride from the model's sidecar. `Def.MoveSpeed` is the nominal speed. |
| Charging (Knight) | `IsCharging` | Same as walking, with the lance down; speed is `MoveSpeed × ChargeAbility.SpeedPct / 100`. |
| Attacking | `AttackStarted` event, or `Action == Attacking` | The attack begins at `AttackStartTick`. The hit lands (melee) or the projectile leaves (ranged) `Def.Attack.WindupTicks` later: fit the animation so its hit frame falls there. The next attack begins no sooner than `Def.Attack.IntervalTicks` after this one began, so the animation may run up to that long. If the target dies during the windup, no hit happens and the unit turns to something else at once. |
| Between attacks | `Action == Idle` and `TargetId != 0` | Stay in a ready stance until the next `AttackStarted`. |
| Casting (Monk) | `AbilityTriggered` event with `Ability.Type == "heal"`, or `RoundTick − CastStartTick < HealAbility.CastTicks` | The heal is applied in the tick of the event; the Monk does not attack for `CastTicks` afterwards. One `Healed` event per healed unit comes in the same tick. |
| Idle | `Action == Idle` and `TargetId == 0` | Rare; units normally walk. |
| Dying | `UnitDied` event | The unit is gone from `Units` in the same step. Keep the view for the death animation, at the event's position. |

Attack period and windup are per unit type and do not change during a match. Damage, health, speed and range can change with research; the simulation applies that, the client only reads `Hp/MaxHp`.

### `Building`

| Member | Meaning |
|---|---|
| `Id`, `Player`, `Def`, `PlacedAs` | `Def` is the current type; it changes when a morph finishes (Market → Guild Hall), the id stays. `PlacedAs` is the type it was placed as. |
| `Cell` | Lowest cell of the footprint in the owner's grid. |
| `X`, `Y`, `HalfWidth`, `HalfHeight` | Centre and half extents in world mm. Buildings never move. |
| `Hp`, `MaxHp`, `IsAlive` | Health. A construction site starts at `map.ConstructionStartHpPct` of its health and gains the rest while it is built. |
| `IsComplete`, `BuildProgressTicks`, `BuildTicks` | **Construction progress** = `BuildProgressTicks / BuildTicks`. A site neither spawns, pays income nor counts for the Bread chain. |
| `SpawnProgressPermille` | **Spawn progress**, 0–1000, for a progress ring. |
| `TicksToNextSpawn` | Ticks until the next unit at the current speed, −1 if it does not spawn right now. |
| `SpawnSpeedPct` | 100 normally, 120 inside a working Bakery's range, 0 while paused. |
| `IsBoosted` | True while a spawn-speed aura (Bakery) covers it. |
| `IsLinked`, `SupplierId` | Bread chain: a Mill is linked while a working Farm is in range, a Bakery while a linked Mill is in range. `SupplierId` is the building it draws from (for the cosmetic carts), 0 if none. Always true for buildings without a link. |
| `IsWorking` | Complete and linked: its aura or production is active. |
| `ProductionProgressPermille` | Progress toward the next Stone of a Quarry, 0–1000. It stands still while the store is full. The stored amount is `Players[p].Special`. |
| `ActiveUpgrade`, `UpgradeProgressTicks` | The upgrade being worked on (null if none) and its progress against `ActiveUpgrade.Ticks`. |
| `IsMature`, `AgeTicks`, `SpawnPauseTicks` | For races with growth or pauses (not Highmark). `AgeTicks` counts from completion. |
| `TargetId` | The unit a castle is shooting at, 0 if none. |

### `Projectile`

`Id`, `Player`, `Def` (`Def.Id` is the model name), `X/Y`, `PrevX/PrevY`, `StartX/StartY`, `TargetX/TargetY` (follows the target if `Def.Homing`), `SourceId`, `TargetId` (0 once the target is gone), `FiredTick`, `FlightTicks`, `IsAlive`. A projectile rests at its start for the remainder of the tick it is fired in and then flies `Def.Speed` mm per tick in a straight line on the ground plane. The arc is visual: raise it by `Def.ArcHeightMm × 4·f·(1−f)` where `f` is the fraction of the way from start to target.

## 7. Events

`match.Events` holds one list per kind of event with everything that happened **during the last `Step()`**. The lists are cleared at the start of the next step. If you run several steps in one frame, read the events after **each** step.

```csharp
foreach (var e in match.Events.DamageDealt) { … }   // no allocation
int n = match.Events.UnitDied.Count;
ref readonly var first = ref match.Events.UnitDied[0];
```

Events are structs that carry ids, type definitions and world positions (mm), so they can be used even if the entity is already gone. Within one list, events are in the order they happened. Positions are those at the moment of the event.

| List | Fields | Raised when |
|---|---|---|
| `UnitSpawned` | `UnitId`, `Player`, `Type` (UnitDef), `X`, `Y`, `BuildingId` (0 for debug spawns) | A unit appears. |
| `UnitDied` | `UnitId`, `Player`, `Type`, `X`, `Y`, `KillerId`, `KillerPlayer`, `AttackType` (index into `Combat.AttackTypes`, −1 if not by an attack) | A unit dies. It is no longer in `Units`. |
| `AttackStarted` | `AttackerId`, `AttackerIsBuilding`, `Player`, `X`, `Y`, `TargetId`, `TargetIsBuilding`, `TargetX`, `TargetY`, `WindupTicks`, `IsRanged` | A unit or castle begins an attack. Start the attack animation and sound here. |
| `DamageDealt` | `SourceId`, `SourcePlayer`, `TargetId`, `TargetIsBuilding`, `TargetPlayer`, `X`, `Y` (target position), `Amount`, `AttackType`, `ArmorType`, `EffectivenessPct`, `Flags`, `RemainingHp` | Health is removed. `Amount` is after the combat matrix and upgrades. `EffectivenessPct` is the matrix entry (200 strong, 35 weak) for colouring damage numbers. |
| `ProjectileFired` | `ProjectileId`, `Type` (ProjectileDef), `SourceId`, `SourceIsBuilding`, `Player`, `X`, `Y`, `TargetId`, `TargetIsBuilding`, `TargetX`, `TargetY`, `FlightTicks` | A ranged attack releases its projectile, `WindupTicks` after `AttackStarted`. `FlightTicks` is exact for targets that stand still. |
| `ProjectileHit` | `ProjectileId`, `Type`, `Player`, `X`, `Y`, `TargetId` (0 = hit the ground), `TargetIsBuilding`, `SplashRadiusMm` | A projectile lands. It is no longer in `Projectiles`. The `DamageDealt` events it causes are in the same tick. |
| `Healed` | `SourceId` (healer, or the unit itself for regeneration), `TargetId`, `Player`, `X`, `Y`, `Amount`, `NewHp` | A unit regains health. |
| `AbilityTriggered` | `UnitId`, `Player`, `UnitType`, `Ability` (AbilityDef: `Type`, `Id`), `X`, `Y`, `TargetId`, `TargetX`, `TargetY` | A Knight's charge lands, a Monk casts a heal, a death burst goes off. |
| `BuildingPlaced` | `BuildingId`, `Player`, `Type` (BuildingDef), `Cell`, `X`, `Y`, `BuildTicks` | A construction site appears (castles too, at round start, with `BuildTicks` 0). |
| `BuildingCompleted` | `BuildingId`, `Player`, `Type`, `X`, `Y` | Construction finished. |
| `BuildingDestroyed` | `BuildingId`, `Player`, `Type`, `X`, `Y`, `KillerId`, `KillerPlayer`, `WasComplete` | A building or construction site is destroyed. It is no longer in `Buildings`. |
| `BuildingStatusChanged` | `BuildingId`, `Player`, `Type`, `X`, `Y`, `IsLinked`, `SupplierId`, `IsBoosted`, `IsMature`, `IsPaused`, `SpawnSpeedPct` | A supply link, the Bakery boost, maturity or a spawn pause of a building changed. Carries the new values. |
| `UpgradeStarted` | `BuildingId`, `Player`, `Upgrade` (UpgradeDef), `X`, `Y`, `Ticks` | An upgrade was paid for and begins. |
| `UpgradeCompleted` | `BuildingId`, `Player`, `Upgrade`, `X`, `Y`, `Level`, `OldType`, `NewType` | Finished. For a morph `NewType` differs from `OldType`: swap the model. For research `Level` is the new level. |
| `GoldTick` | `Player`, `Amount`, `Gold` (new total) | Every `Economy.GoldTickInterval` ticks, once per player. |
| `Bounty` | `Player` (receiver), `Amount`, `X`, `Y`, `VictimId`, `VictimIsBuilding` | Gold for a kill. Position of the victim, for a floating "+3". |
| `ResourceProduced` | `Player`, `BuildingId`, `X`, `Y`, `Amount`, `Total` (new stored amount) | A Quarry delivers Stone. |
| `CommandRejected` | `Player`, `Command`, `Reason` | A queued command failed when it was applied. |
| `RoundStarted` | `Round` | A round begins (also readable right after the constructor). |
| `RoundEnded` | `Round`, `Winner`, `Reason`, `RoundsWonPlayer0`, `RoundsWonPlayer1`, `RoundTicks` | A round is decided. |
| `MatchEnded` | `Winner`, `RoundsWonPlayer0`, `RoundsWonPlayer1` | The series is decided. Comes in the same tick as the last `RoundEnded`. |

`DamageFlags` (combinable): `Splash` (secondary target of an area attack), `Reflected` (returned to a melee attacker), `Empowered` (boosted by an ability such as the charge: show a bigger number), `Killed` (the target died from this), `Ability` (from an ability, not a normal attack).

Typical sequences:

- Melee: `AttackStarted` → `WindupTicks` later `DamageDealt` (and `UnitDied` + `Bounty` if it killed).
- Ranged: `AttackStarted` → `WindupTicks` later `ProjectileFired` → `FlightTicks` later `ProjectileHit` + `DamageDealt` (+ splash `DamageDealt` with the `Splash` flag).
- Knight's first hit: `AttackStarted` → `AbilityTriggered(charge)` + `DamageDealt` with `Empowered` in the same tick.
- Building: `BuildingPlaced` → `BuildingCompleted` → `UnitSpawned` every interval → … → `BuildingDestroyed` + `Bounty`.

## 8. Stepping and interpolation

The simulation moves in 50 ms steps; the screen runs faster. Step from an accumulator and draw every moving thing between its previous and its current position:

```csharp
private const double TickSeconds = 1.0 / SimTime.TicksPerSecond;
private double _accumulator;

public override void _Process(double delta)
{
    _accumulator += delta * gameSpeed;
    while (_accumulator >= TickSeconds)
    {
        _match.Step();
        HandleEvents(_match.Events);      // after every single step
        _accumulator -= TickSeconds;
    }

    float alpha = (float)(_accumulator / TickSeconds);   // 0 … 1 between the last two ticks
    foreach (Unit u in _match.Units)
    {
        float x = Mathf.Lerp(u.PrevX, u.X, alpha) * 0.001f;
        float z = Mathf.Lerp(u.PrevY, u.Y, alpha) * 0.001f;
        _views[u.Id].Position = new Vector3(x, 0, z);
    }
}
```

- `PrevX/PrevY` are overwritten at the start of each step, so the pair (`Prev`, current) always describes the last tick. A view drawn this way lags the simulation by at most one tick (50 ms).
- New units and projectiles start with `Prev == current`, so they do not slide in from the origin.
- The same pattern works for `Projectile`. Buildings do not move.
- Cap the number of steps per frame (for example 5) so a long frame cannot start a spiral; for a fast-forward button raise `gameSpeed` and the cap.
- During `Intermission` nothing moves and `Prev` stays as it was; draw with `alpha = 1` or simply keep stepping (the countdown needs the steps).

## 9. AI

- **Built-in:** set `PlayerConfig.AiDifficultyId` to an id from `data.Ai.Difficulties` (`easy`, `medium`, `hard`). The AI thinks inside `Step()` and issues the same commands a player could. It sees only the public state on this page, gets no extra gold and no hidden information on any level; the levels differ in how fast they act, how often they pick badly and which parts of the game they use (ai.json, see DATA.md).
- **Both sides AI:** set the id on both players (the client's `--autoplay`).
- **Your own:** implement `IAiController` and pass it as `PlayerConfig.Controller`.

```csharp
public interface IAiController
{
    void OnRoundStarted(Match match, int player);                  // before the first tick of every round
    void Think(Match match, int player, List<Command> commands);   // every tick of a running round; add commands
}
```

Commands a controller adds apply in the same tick. Commands for the other player are ignored. A controller that should be deterministic must use its own `SimRng` and must not read clocks.

## 10. Determinism and lockstep

- Same `GameData`, same `MatchConfig` and the same commands with the same `ApplyTick` give the same state on every tick on every machine. `Checksum()` hashes the complete state (players, buildings, units, projectiles, RNG); compare it between peers every few ticks to detect a desync.
- For lockstep play, send each command with `ApplyTick = match.Tick + delay` to both peers and `Enqueue` it on both. Arrival order does not matter (section 5).
- The built-in AI is deterministic too: it has its own random generator derived from the seed. A replay needs only the seed and the players' commands (and the AI config).
- `Match` is not thread-safe. Use one match from one thread; run different matches on different threads freely.

## 11. Debug helpers

`match.Debug` changes the match outside the command queue. It exists for stress tests, debug keys and test setups; do not use it in normal play, and note that events raised by a debug call made between two steps are cleared by the next `Step()`.

| Method | Effect |
|---|---|
| `SpawnUnit(player, unitId, x, y)` | Spawns a unit at a world position (clamped to the field). For `--stress=N`. |
| `AddGold(player, amount)`, `AddSpecial(player, amount)` | Gives (or takes) resources. |
| `FinishConstruction()`, `FinishUpgrades()` | Completes all sites / running upgrades on the next tick. |
| `Damage(entityId, amount)`, `RestoreHealth(entityId)` | Direct damage ignoring armor; full heal. |
| `PauseSpawning(buildingId, ticks)` | Stops a building's spawn timer for a while. |

## 12. Rules the client can rely on

Short version of what the simulation does, so that views and effects match it:

- **Gold:** every `GoldTickInterval` ticks each player receives `Income`. A building adds its income when it is **completed** and loses it when destroyed.
- **Spawning:** a completed military building spawns one unit every `SpawnIntervalTicks` (faster with Bread), directly in front of it on the side facing the enemy, or beside it if the front is built over.
- **Movement:** units walk out of their base, down the lane (drifting toward the middle band so the armies meet) and toward the enemy castle. They avoid each other and walk around buildings. There is no pathfinding beyond a flow field per build zone, and units cannot leave the battlefield.
- **Targets:** a unit attacks the nearest enemy unit within its acquisition range, and enemy buildings (castle included) when no unit is near. Trebuchets take a building first and cannot hit units closer than their minimum range. Castles shoot units only.
- **Damage:** `Damage × matrix[attack type][armor type] / 100`, then research modifiers, at least 1. All buildings have Fortified armor. Splash damage hits enemy units only, never friends, never buildings.
- **Death:** at 0 health, in the same tick. The killer's player receives the bounty.
- **Bread:** Farm → Mill → Bakery must each stand within the link range (centre to centre) of the one before. Military buildings whose centre lies within the Bakery's `Aura.RadiusMm` of a working Bakery spawn 20 % faster. Several Bakeries do not add up. If a link is destroyed, the boost stops in that tick and returns when the link is rebuilt.
- **Stone:** each completed Quarry produces 1 Stone per interval and adds 5 to the store limit.
- **Numbers:** every value mentioned here comes from `game/data`; read it from `GameData` rather than copying it.

## 13. Added in stage 2 (2026-12-19): Verdant Choir

Nothing described above was renamed, removed or changed in meaning. Everything in this section is new. A client written against sections 1–12 keeps working; it needs the points below to show the second race.

### Map: bigger build zone, castle in the middle, lane narrower than the bases

`map.json` changed (GAME_DESIGN §9.1). No member was renamed; only the numbers the members return are different. A client that reads sizes from `data.Map` needs no change; anything hard-coded to the old 18 x 12 zone does.

| | Stage 1 | Now |
|---|---|---|
| Build zone (`ZoneCols` x `ZoneRows`) | 18 x 12 cells (36 m x 24 m) | **28 x 20 cells (56 m x 40 m)** |
| Castle (`CastleCell`, 4 x 4) | (0, 4), at the back edge | **(12, 8): the exact middle of the zone**, cells 12-15 x 8-11, centre at local (28 m, 20 m) |
| Lane between the zones (`LaneLengthMm`) | 68 m | 68 m (unchanged) |
| Field (`LengthMm` x `WidthMm`) | 140 m x 24 m | **180 m x 40 m** |
| Lane band (`LaneHalfWidthMm`) | 6 m to either side of the centre line | **8 m to either side: the lane is 16 m wide, the bases are 40 m wide** |

- Buildings can be placed in front of the castle, beside it and behind it. Units that spawn behind it walk around it.
- **The lane is narrower than the bases.** New: `MapDef.LaneRowFirst` / `LaneRowLast` (rows 6 and 13 with the current data) are the grid rows that open onto the lane. A player's units leave the base only through the front column of these rows, the "mouth", so units from the flanks funnel toward it; in the lane they walk inside the band `WidthMm / 2 +- LaneHalfWidthMm`. The ground of the lane outside the band is not forbidden: a unit that chases a target may step onto it and walks back afterwards. Draw it as rough ground rather than as a wall. Nothing leaves the field (`0..LengthMm`, `0..WidthMm`).
- If a player builds the mouth shut, the units leave through any free cell of the front column; if the whole front is shut they walk through their own buildings (the fallback from stage 1).
- The castle shoots 17 m from its centre. That covers the middle of the zone (roughly columns 6-22, rows 2-17) and **not** the ground at the front edge, at the back edge or in the corners. The defensive buildings of §9.2 are for those.

### Units never block their own side (GAME_DESIGN §9.5)

Movement rule change, no API change. Units of one player walk through and past each other; overlapping allies only nudge each other sideways. Enemies still push each other apart in every direction, so a front line holds. For the client this means: bodies of one side may overlap for a moment in a crowd (a narrow gap, the first second after a spawn, many attackers on one target), and a unit whose `Action` is `Moving` really moves (measured: at most 0.9 s on one spot in crowds of 300; before the change up to 53 s). Interpolation and animation rules are unchanged.

### Demolish (GAME_DESIGN §9.4)

A third command next to place and upgrade. All additions; nothing existing changed.

```csharp
CommandResult ok = match.CanDemolish(player, building.Id);          // for the button state
int refund = match.GetDemolishRefund(building.Id);                    // gold, for the tooltip; changes with the building's health
match.Enqueue(new DemolishBuildingCommand(player, building.Id));
```

| Member | Meaning |
|---|---|
| `DemolishBuildingCommand(Player, BuildingId)` | Tears the building down in the tick it applies. Works on finished buildings, construction sites and buildings that are busy with an upgrade (the upgrade is lost). |
| `Match.CanDemolish(player, buildingId)` | `Ok`, or `UnknownBuilding`, `NotYourBuilding`, `CannotDemolishCastle` (new), `RoundNotRunning`, `InvalidPlayer`. |
| `Match.GetDemolishRefund(buildingId)` | Gold the owner gets right now. Finished building: `GoldSpent x refundPct (50) x Hp / MaxHp`. Construction site: `GoldSpent x constructionRefundPct (75)`, reduced only if the site was damaged (a site's low health from being unfinished does not count). 0 for a castle or an unknown id. |
| `Match.GetDemolishSpecialRefund(buildingId)` | Stone/Sap that comes back. 0 with the shipped data (`specialRefundPct` 0). |
| `Building.GoldSpent`, `Building.SpecialSpent` | What the owner has put into this building: its price (the rising Market price it was actually bought for) plus every upgrade bought at it. |
| `Events.BuildingDemolished` | `BuildingDemolishedEvent(BuildingId, Player, Type, X, Y, Refund, SpecialRefund, WasComplete)`. **No `BuildingDestroyed` event is raised for a demolished building** and nobody gets a bounty: remove the model without a ruin, show `+Refund` gold. The building is gone from `match.Buildings` after this tick, like a destroyed one. |
| `EconomyDef.DemolishRefundPct`, `DemolishConstructionRefundPct`, `DemolishSpecialRefundPct` | The three data values (`economy.json`, `demolish`). |
| `PlayerStats.BuildingsDemolished`, `GoldRefunded` | For the end-of-round screen. `BuildingsLost` does not count demolished buildings. |

In the tick of the command: the cells are free (a `PlaceBuildingCommand` for the same cells in the next tick is accepted), the flow field is rebuilt, income, aura and supply links are recomputed (`BuildingStatusChanged` for buildings that lose their supplier or their boost), `PlayerState.GetOwnedCount` drops so the next Market is cheaper again. Units inside the footprint are not affected.

### Last Resort (GAME_DESIGN §9.6)

Every player has an emergency power: pick a point in the own build zone, and after a warning every enemy unit in a circle dies.

```csharp
var rules = match.Data.Map.LastResort;                 // Charges 2, CooldownTicks 600, WarningTicks 20, RadiusMm 10000
var me = match.Players[player];
CommandResult ok = match.CanUseLastResort(player, worldX, worldY);   // button state and cursor colour
match.Enqueue(new UseLastResortCommand(player, worldX, worldY));
```

| Member | Meaning |
|---|---|
| `UseLastResortCommand(Player, X, Y)` | World millimetres. The centre must lie inside the player's own build zone; the circle may reach beyond it. |
| `Match.CanUseLastResort(player, x, y)` | Checks in this order: `LastResortNoCharges`, `LastResortOnCooldown` (also while a strike is pending), `LastResortOutsideOwnZone` (all new), else `Ok`. So `LastResortOutsideOwnZone` means "ready, but not there". |
| `PlayerState.LastResortCharges` | Uses left. Reset to `rules.Charges` at every round start (or only once per match if `rules.ChargesPerMatch`). |
| `PlayerState.LastResortCooldownTicks` | Ticks until the next use is possible, 0 = ready. Full value: `rules.CooldownTicks`. Reset to 0 at round start. |
| `PlayerState.PendingLastResort` | `LastResortStrike? (X, Y, RadiusMm, ImpactTick)`: the strike that was called and has not landed. Null otherwise. `ImpactTick` is on the `match.Tick` clock. |
| `Events.LastResortCalled` | `LastResortCalledEvent(Player, EffectId, X, Y, RadiusMm, WarningTicks, ImpactTick, ChargesLeft)`. Raised in the tick the command applies. **Both sides see it**: draw the warning circle for `WarningTicks` ticks. |
| `Events.LastResortStruck` | `LastResortStruckEvent(Player, EffectId, X, Y, RadiusMm, UnitsKilled, UnitsDamaged)`. Raised in tick `ImpactTick`. Every killed unit also raises a normal `UnitDied` event in the same tick with `KillerPlayer` = the caller, `KillerId` 0 and `AttackType` -1, so death animations and counters work unchanged. |
| `RaceDef.LastResortId`, `LastResortName` | Presentation id and name: `signal_fire` / "Signal Fire" (Highmark), `grove_wrath` / "Wrath of the Grove" (Verdant). `EffectId` in both events is this id. |
| `MapDef.LastResort` (`LastResortDef`) | `Charges`, `ChargesPerMatch`, `CooldownTicks`, `WarningTicks`, `RadiusMm`, `SpareFromTier`, `SparedDamagePct`. |
| `PlayerStats.LastResortsUsed`, `LastResortKills` | For the end-of-round screen. |

Rules the client can rely on:

- A unit is hit if its body touches the circle: distance from the centre <= `RadiusMm + unit.Radius`, measured in the impact tick (units keep walking during the warning).
- Only enemy **units** are hit. Own units, all buildings and projectiles in flight are untouched. No bounty is paid (`Events.Bounty` stays empty for these kills).
- Abilities that trigger on death still do (a death burst happens).
- Data switch, off in the shipped data: with `SpareFromTier` > 0, units of that tier or higher lose `SparedDamagePct` of their full health instead of dying. They raise `DamageDealt` (`SourceId` 0, `AttackType` -1, flag `Ability`) and count in `UnitsDamaged`; one that had less health than that dies and counts in `UnitsKilled`.
- A strike that is still pending when the round ends never lands.
- Step order: pending strikes and cooldowns are handled at the very start of a tick, before commands. So after the command applied in tick T, `LastResortCooldownTicks` reads `CooldownTicks` and the strike lands in tick `T + WarningTicks`.
- The AI uses its Last Resort too (see `ai.json`, `rules.lastResort*`).

### Choosing the race

`races.json` now has two races: `highmark` and `verdant`. Pass the id in `PlayerConfig.RaceId`; either side can be either race. `data.Races` lists them in file order (Highmark first), `race.BuildMenu` is the build menu, `race.Upgrades` the research list. The AI plays both (`AiDifficultyId` as before).

Verdant ids (models, sounds, effects): units `thornling`, `seedcaster`, `mossback_treant`, `bloom_oracle`, `elder_walker`; buildings `bramble_nest`, `pollen_spire`, `root_hollow`, `moonpetal_shrine`, `ancient_seed`, `sap_well`, `verdant_castle`; projectiles `seed_pod` (Seedcaster), `sap_glob` (Bloom Oracle), `thorn` (castle); upgrades `living_walls`, `ironbark`, `barbed_thorns`, `heavy_pods`, `deep_roots`.

### Rootgrowth: saplings and mature buildings

Every Verdant building except the castle starts as a sapling when its construction is complete and matures `race.Growth.MatureAfterTicks` later (3 minutes). Saplings spawn slower, mature buildings faster; `Building.SpawnSpeedPct` already contains this (71 for a sapling, 115 once mature, times any other bonus).

| New member | Meaning |
|---|---|
| `Building.MaturityPermille` | Growth 0–1000. 0 while under construction and at completion, 1000 once mature. **Always 1000 for buildings that do not grow** (all Highmark buildings, both castles), so "show the sapling model while `MaturityPermille < 1000`" is the whole rule. |
| `Building.TicksToMature` | Ticks until it matures, 0 once mature or if it does not grow. For a tooltip. |
| `Building.IsMature` (existed) | True once a growing building has matured. Stays false for buildings that do not grow. |
| `Events.BuildingMatured` | `BuildingMaturedEvent(BuildingId, Player, Type, X, Y)`, raised once in the tick a sapling matures. Swap `<id>_sapling.glb` for `<id>.glb` here. A `BuildingStatusChanged` event with `IsMature = true` is raised in the same tick, as before. |
| `RaceDef.Growth` (existed) | `MatureAfterTicks`, `YoungIntervalPct` (140), `MatureSpeedPct` (115). Null for Highmark. |

A building keeps its age when it is damaged; a destroyed and rebuilt building starts as a sapling again.

### Sap

Sap is Verdant's special resource and works like Stone from the client's side: `Players[p].Special` is the stored amount, `Players[p].SpecialCap` the limit, `race.SpecialResourceId` / `SpecialResourceName` are `sap` / `Sap`, and `Events.ResourceProduced` reports every drop with the building it came from.

What differs from Stone:

- **There is no producer building.** Every mature Verdant building (military buildings and the Sap Well, not the castle) drips `Def.Produces.Amount` Sap every `Def.Produces.IntervalTicks`. `Def.Produces.RequiresMature` is true for these.
- **The limit belongs to the race**, not to a building: `RaceDef.SpecialResourceCap` (new; 0 for Highmark, whose limit still comes from its Quarries). `Players[p].SpecialCap` is the number to show for either race.
- `Building.ProductionProgressPermille` (existed) runs on every mature Verdant building, so each one can show its own drop forming. It is 0 for saplings and stands still while the store is full.

### Units: state for animation

The table in section 6 applies unchanged. Per unit:

| Unit | What to read |
|---|---|
| Thornling | Melee. Returns 10 % of melee damage: a `DamageDealt` event with `Flags` containing `Reflected`, source = the Thornling, target = the attacker, in the tick it was hit. No `AbilityTriggered` event (it would fire on every hit). |
| Seedcaster | Ranged, projectile `seed_pod`, homing. `ProjectileHit.SplashRadiusMm` > 0; the units around the target get `DamageDealt` with the `Splash` flag. |
| Mossback Treant | Melee. While it regenerates it raises one `Healed` event per second with `SourceId == TargetId`. For the `regen` clip: it is regenerating when `Action == Idle or Moving`, `Hp < MaxHp` and it has received such an event within the last `RegenerationAbility.IntervalTicks`; simpler and equivalent for a looping clip: start it on the event and stop it when no event came for `IntervalTicks + 1` ticks. |
| Bloom Oracle | Ranged, projectile `sap_glob`. Heals exactly as the Monk does, with other numbers: `AbilityTriggered` with `Ability.Type == "heal"` (`Ability.Id == "bloom"`), `CastStartTick`, one `Healed` event. One target per cast, every 6 s. |
| Elder Walker | Melee, slow (`Def.Attack.IntervalTicks` 3 s, windup 1.2 s). Walks to enemy buildings before units. Every hit on a building raises `AbilityTriggered` with `Ability.Type == "uproot"`, `TargetId` = the building, and the `DamageDealt` event of that hit carries the `Empowered` flag. Its radius is 1.7 m: use `Unit.Radius` for selection circles and health-bar width. |

`AbilityDef.Id` is the effect key and differs from `Type` where two units share a mechanic: `thorns` (reflect), `regrowth` (regeneration), `bloom` (heal), `uproot`. The Highmark ids did not change.

### Uprooted buildings

A production building hit by an Elder Walker stops spawning for `UprootAbility.SpawnPauseTicks` (5 s), and each hit starts the pause again. The client sees this through members that existed before: `Building.SpawnPauseTicks > 0`, `Building.SpawnSpeedPct == 0`, `SpawnProgressPermille` standing still, and a `BuildingStatusChanged` event with `IsPaused` true when the pause starts and false when it ends. Castles are not affected (they do not spawn) but take the bonus damage.

### New ability class

`UprootAbility : AbilityDef` with `BuildingDamagePct` and `SpawnPauseTicks`. Find it like the others: `unit.Def.Abilities`.

### Example

```csharp
var match = new Match(data, new MatchConfig
{
    Seed = 7,
    Player0 = new PlayerConfig("verdant"),             // the player
    Player1 = new PlayerConfig("highmark"),            // nobody plays this side
});
match.Enqueue(new PlaceBuildingCommand(0, "bramble_nest", new Cell(8, 0)));
for (int i = 0; i < 20 * 60 * 5; i++)
{
    match.Step();
    foreach (var e in match.Events.BuildingMatured)
        Console.WriteLine($"{e.Type.Id} #{e.BuildingId} matured at tick {match.RoundTick}");
}
var nest = match.Buildings.First(b => b.Def.Id == "bramble_nest");
Console.WriteLine($"{nest.MaturityPermille} {nest.SpawnSpeedPct} Sap {match.Players[0].Special}/{match.Players[0].SpecialCap}");
```
