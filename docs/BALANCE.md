# Lane Wars – Balance findings (Highmark mirror)

What the auto-battle tool measured with the data in `game/data` as of this stage, what was changed because of it, and what is still wrong. Only Highmark exists so far, so every number is a mirror match.

All raw output of the runs below is in `out/balance_final.txt`, with one `out/balance_*.json` and `out/balance_*_rounds.csv` per batch (the folder is not in git; section 1 shows how to produce it again). Runs are deterministic: the same command gives the same numbers.

## Summary

| Target | Result |
|---|---|
| Round length 8–15 min between equal AIs | Hard mirror: average 12:29, median 12:29, 93 % of rounds inside 8–15 min. Medium mirror 13:48 (79 %), Easy mirror 12:02 (94 %). |
| Economy-first about as good as army-first | 49.8 : 50.2 and 47.5 : 52.5 in two batches of 1,000 rounds (±3.1). |
| No side advantage | Player 0 wins 49.4 % of 1,000 mirror rounds; 50.1 % over all 6,800 rounds of the final batches. |
| Difficulty ladder | Hard beats Medium 84 %, Medium beats Easy 76 %, Hard beats Easy 79 %. |
| Easy is beatable | A fixed build order with one Market wins 77–82 % against Easy (section 5). |
| Hard does not cheat | Same gold, same information, same rules; covered by a test. |

Three things are **not** good and are described in section 6: every AI level, Hard included, loses more often than not to one simple fixed build order; the opening balance depends on the castle's damage to a degree that makes it fragile; and Trebuchets, Monks and Castle Walls are hardly used.

## 1. The tool

```
dotnet build src/LaneWars.AutoBattle -c Release
src/LaneWars.AutoBattle/bin/Release/net8.0/LaneWars.AutoBattle.exe --help
```

| Command | What it shows |
|---|---|
| `--rounds 1000 --p0 highmark:hard --p1 highmark:hard --out mirror` | A batch between two AIs: win rates, round lengths, economy, pick rates, damage per gold. `--out` also writes JSON and a CSV with one line per round. |
| `--swap --p0 highmark:hard:highmark_army_first --p1 highmark:hard:highmark_economy_first` | Two forced openings against each other, sides swapped every second round. |
| `--swap --p0 "highmark:build:market>barracks+archery_range" --p1 highmark:hard` | A fixed build order (one Market, then Barracks and Archery Range in turn for the whole round) against an AI. |
| `--matrix --sets "stable;barracks+archery_range"` | Fixed compositions against each other at equal gold, without any AI. |
| `--trace 7` | One round as a timeline, a line every 30 game seconds. |
| `--bench 600` | Milliseconds per tick with at least 600 units fighting. |
| `--data DIR` | Use another data folder: copy `game/data`, change a value, compare. |

A batch of 1,000 full rounds (about 210 hours of game time) takes about 30 seconds on a 20-thread desktop.

## 2. How a round goes

Hard against Hard, 1,000 rounds, seeds 1–1000:

| | |
|---|---|
| Ends by | Castle destroyed 999, time limit (25 min) 1 |
| Length | average 12:29, median 12:29, shortest 9:14 |
| Gold per side | 4,720 earned, a third of it from bounties; about 4,560 spent; income at the end 53 per 10 s |
| Units | 420 spawned per side; 182 alive at the peak on average, 553 at most |
| Winner's castle | at 100 % health at the end in practically every round |

The last line is the most important property of the game as it stands: **rounds are decided in the field, not at the castle.** The side that wins a large fight keeps most of its units, collects the bounties and meets the loser's reinforcements one at a time. A lead grows; comebacks are rare. Most of the tuning below is about when that decisive fight happens and what a player can do before it.

What the two Hard AIs build, per side and round:

| Building | Built in | Average | Winners | Losers |
|---|---|---|---|---|
| Barracks | 100 % | 9.3 | 7.3 | 11.2 |
| Archery Range | 100 % | 3.2 | 2.5 | 3.9 |
| Stable | 100 % | 10.0 | 11.6 | 8.5 |
| Monastery | 37 % | 0.7 | 1.0 | 0.4 |
| Siege Workshop | 7 % | 0.1 | 0.1 | 0.2 |
| Market | 98 % | 1.0 | 1.0 | 1.0 |
| Quarry | 70 % | 0.7 | 1.0 | 0.4 |
| Farm, Mill, Bakery | 65–68 % | 0.7 each | 1.0 | 0.3 |

Read "winners" and "losers" with care. Losers own more Barracks because a side under attack buys the cheapest thing it can; winners own the Bread chain and the Quarry because the AI only buys them once it has ten military buildings, which the side that is ahead reaches first. These columns show what a winning position looks like, not what causes it.

| Unit | Spawned per round | Damage dealt per unit | Damage per gold of its building | Kills per unit |
|---|---|---|---|---|
| Militia | 251 | 213 | 72 | 0.27 |
| Longbowman | 71 | 897 | 180 | 1.40 |
| Knight | 97 | 1,073 | 40 | 1.15 |
| Monk | 1.3 | 345 (and 1,270 healed) | 3 | 0.27 |
| Trebuchet | 0.3 | 4,993 | 27 | 3.19 |

Damage per gold makes the Longbowman look best and the Knight worst. It leaves out who takes the hits: Longbowmen deal that damage because Militia and Knights stand in front of them. Section 3 is the better measure of unit strength.

Upgrades: Tempered Spears are bought in 68 % of sides, Bodkin Arrows in 32 %, Knight Armor in 27 %, Masonry in 7 %, Castle Walls in 1 %.

## 3. Unit balance: fixed compositions

Each side builds only its rotation of buildings, as fast as it can pay, with no economy and no AI; 40 rounds per pair. The number is the win rate of the row against the column.

| | Barr | Arch | Stab | B+A | B+S | A+S | B+A+S | B+A+Mon | B+S+Mon |
|---|---|---|---|---|---|---|---|---|---|
| **Barracks** | – | 50 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| **Archery Range** | 50 | – | 68 | 0 | 8 | 100 | 0 | 3 | 78 |
| **Stable** | 100 | 33 | – | 25 | 88 | 85 | 5 | 3 | 93 |
| **B + A** | 100 | 100 | 75 | – | 38 | 100 | 98 | 100 | 73 |
| **B + S** | 100 | 93 | 13 | 63 | – | 0 | 0 | 100 | 40 |
| **A + S** | 100 | 0 | 15 | 0 | 100 | – | 58 | 55 | 100 |
| **B + A + S** | 100 | 100 | 95 | 3 | 100 | 43 | – | 63 | 45 |
| **B + A + Monastery** | 100 | 98 | 98 | 0 | 0 | 45 | 38 | – | 13 |
| **B + S + Monastery** | 100 | 23 | 8 | 28 | 60 | 0 | 55 | 88 | – |

- **Results are close to all-or-nothing.** Few cells are between 20 and 80. That is the snowball from section 2 seen from another side: a small edge in the first fights decides the round.
- **No composition beats all others.** Barracks + Archery Range is the strongest (it loses only to Barracks + Stable, 38 : 62), Barracks + Stable loses to pure Stables, pure Stables lose to Barracks + Archery Range. There are several such circles.
- **Mixed armies beat pure ones**, as the combat matrix intends, with two exceptions worth a look: pure Archery Ranges beat Stables + Archery Ranges every time (in rounds of 15 minutes, so by out-lasting them), and pure Stables beat two of the three two-building mixes.
- **Monasteries do not pay for themselves at equal gold.** Barracks + Archery Range + Monastery loses every round against the same army without Monasteries; Barracks + Stable + Monastery is about level with Barracks + Stable (60 %). A Monastery costs 220 gold for a unit that mostly heals, and in fights that are over quickly the healing does not make up for the missing fighters.

The Knight was changed twice because of this table. At 1,100 health and 58 damage every army with Stables lost to Barracks + Archery Range, so nothing but tier 1 was worth building. At 1,650 / 75 pure Stables beat seven of the eight other compositions, and a script that built only Archery Ranges and Stables beat the Hard AI in 98 % of rounds. The current 1,500 / 70 sits between the two. The step between "too weak" and "too strong" is small, which is again the snowball.

## 4. Openings and the castle

Hard AI on both sides, each forced into one opening, sides swapped every second round:

| Matchup | Rounds | Result |
|---|---|---|
| Army first against Economy first | 1,000 (seeds 1–1000) | 49.8 : 50.2 |
| Army first against Economy first | 1,000 (seeds 5001–6000) | 47.5 : 52.5 |
| Balanced against Army first | 600 | 54.7 : 45.3 |
| Balanced against Economy first | 600 | 68.8 : 31.2 |

Army first and Economy first are even, which was the target. The third opening is not in line: Barracks, Market, Archery Range beats Market, Barracks, Archery Range clearly although it is only level with Army first. Opening order matters more than it should.

The castle's attack is the lever that sets this balance (DATA.md explains why it shoots at all). The same matchup, 400 rounds each, with only the castle changed:

| Castle volley | Army first wins |
|---|---|
| 45 damage, 17 m | 9 % |
| 52 damage, 17 m | 22 % |
| 60 damage, 17 m | 35 % |
| **70 damage, 17 m (shipped)** | **48 %** |
| 60 damage, 15 m | 3 % |
| 50 damage, 16 m | 8 % |

Two things to know before touching these numbers:

1. **The slope is steep.** Ten points of damage move the result by 13 points, two metres of range by 30.
2. **The direction is not the intuitive one, and it has changed.** With this AI a weaker castle helps the economy opening. With the AI as it was before Hard learned to prefer Stables (same rules, same units) the balance point was at 60 damage, and 70 damage gave army first 62 %. The castle does not simply "protect the greedy player"; it decides who wins the fight in front of a base, and that depends on what both sides built by then.

So the 50 : 50 above is a property of this castle together with this AI. It has to be measured again after any change to unit stats or to `ai.json`, and it says little about two human players.

What was tried and dropped: a castle that hits a single target. It either stops small early groups completely or does nothing against large ones; no value in between gave both openings a chance.

## 5. The AI levels

600 rounds per pair, sides swapped:

| | Win rate | Average length |
|---|---|---|
| Hard against Medium | 84.3 % | 11:57 |
| Medium against Easy | 76.2 % | 11:59 |
| Hard against Easy | 78.7 % | 11:08 |

What separates the levels, found by switching one feature at a time on a reference AI (these comparisons were made during tuning with older data; the direction of each effect is reliable, the exact numbers are not, so none are given):

- **Deciding more often and never skipping** is worth the most. Easy thinks every 10 s and skips half of its turns; late in a round it cannot spend its income.
- **Saving for an expensive building instead of always buying the cheapest** is second. An AI that never saves only ever buys the cheapest building on the menu.
- **Preferring higher tiers** (`tierBonusPct`, Hard only, together with more patience) took Hard against Medium from 75 % to 84 %.
- **Counter-picking with the combat matrix** helps a little.
- **Bread chain, Quarry and upgrades** were about neutral: they cost a fight's worth of gold at the moment of buying and pay back only in rounds that last.
- **A higher share of Markets** and **more variety for its own sake** made the AI worse.

Simple fixed build orders against the AI, 300 rounds each, sides swapped (win rate of the build order):

| Build order, repeated for the whole round | vs Easy | vs Medium | vs Hard |
|---|---|---|---|
| Barracks, Archery Range | 50 % | 21 % | 36 % |
| Stable | 17 % | 10 % | 13 % |
| Archery Range, Stable | 69 % | 62 % | 32 % |
| Barracks, Stable | 86 % | 22 % | 16 % |
| Barracks, Archery Range, Stable | 53 % | 32 % | 41 % |
| one Market, then Barracks, Archery Range | 82 % | 65 % | **62 %** |
| one Market, then Barracks, Archery Range, Barracks, Stable | 77 % | 73 % | **61 %** |

Hard wins a little less often against Easy than against Medium. The likely reason is the weakness in section 6, point 1: Easy's random mix of buildings is closer to the armies Hard handles badly than Medium's is. This was not examined further.

Easy is beatable by a player who does the obvious thing; a test (`AiTests`) keeps it that way. The last two lines are the problem described next.

## 6. What is still wrong

**1. Hard is not hard.** A script that places one Market and then alternates Barracks and Archery Range, never reacts and never upgrades, wins 62 % of its rounds against the Hard AI. The reason is visible in sections 2 and 3: Hard now builds ten Stables a round, and Barracks + Archery Range beats Stable-heavy armies at equal gold. Its counter-picking does not see that, because it compares attack and armor types only and knows nothing about what a unit costs or how long it lives. Before the tier preference was added Hard had the opposite hole: it lost 81 % of its rounds to Archery Range + Stable. The setting moved the weakness; it did not remove it. An AI that is hard for a person needs a better estimate of army strength (cost, health and damage, not only types) and a reaction to the composition it is losing to. That is a piece of work of its own, in `StandardAi` and `ai.json`, and should come before the levels are shown to players as "Hard".

**2. The balance is a knife edge.** Because fights are winner-take-all, small changes flip results: ten points of castle damage, 150 Knight health. The numbers in this document are correct for this data and will not survive the next change untested. Ways to soften it, all of them design decisions: units that retreat or a lane with a second front, bounties that pay less to the side that is ahead, reinforcements that arrive in waves instead of one by one, or a castle whose strength falls with the number of its owner's units nearby.

**3. Three parts of Highmark are barely in the game.**
- *Trebuchet / Siege Workshop:* built in 7 % of sides, 0.3 Trebuchets per round. At 450 gold and 2 Stone it comes when the round is decided, and since rounds are decided in the field there is rarely a castle left to break. It needs a cheaper price or an earlier job.
- *Monk / Monastery:* does not pay for itself at equal gold (section 3), and the Hard AI almost stopped building it (0.7 per side). A stronger or cheaper heal is the obvious thing to try.
- *Castle Walls:* bought in 1 % of sides. A castle is almost never damaged before the round is lost.

**4. The Balanced opening beats Economy first 69 : 31** while being level with Army first. Not understood yet.

**5. Round length is at the upper end of the target for Medium** (13:48, 21 % of rounds longer than 15 min). About one round in 500 between equal AIs reaches the 25-minute limit and is decided by castle health.

**6. These are AI-against-AI numbers.** Nothing here was played by a person. Placement in particular is only as good as the AI's simple column rules, so the value of the Bakery's range and of protecting buildings near the castle is untested.

## 7. Performance

`--bench`, Release build, one thread, a constructed late-game fight kept at the unit count by spawning replacements:

| Units | Average | Median | 99th percentile | Slowest tick |
|---|---|---|---|---|
| 600 | 0.24–0.35 ms | 0.19–0.24 ms | 0.7–1.2 ms | 1.0–4.1 ms |
| 1,000 | 0.52–0.60 ms | 0.43–0.58 ms | 1.0–2.0 ms | 1.5–3.1 ms |

The ranges are five runs on a desktop that was also doing other work; the slowest single tick varies most. A tick is 50 ms of game time, so 600 units use well under 1 % of it; the target was "well under 2 ms". The simulation allocates about 700 bytes per tick in this benchmark, almost all of it from the benchmark's own spawning. Real rounds between Hard AIs peak at 182 units on average and 553 at most; the largest count in any batch of this document was about 1,200.
