# Timed escapes and regression tests in other scenarios

2026-12-13 · Windows x64 · Wesnoth 1.18.8 · Headless

## Heir to the Throne opening scenario

| Group | Seeds | Wins | Losses | Danger handoffs | Win rate |
| --- | --- | ---: | ---: | ---: | ---: |
| Previous, Challenging | 1701–1720 | 8 | 11 | 1 | 40% |
| Revised, Challenging | 1701–1720 | 13 | 5 | 2 | 65% |
| Revised, independent retest | 1801–1820 | 18 | 1 | 1 | 90% |
| Challenging retest after keep defense changes | 2001–2010 | 8 | 1 | 1 | 80% |
| Revised, Challenging total | 50 games in three groups | 39 | 7 | 4 | **78%** |
| Normal, one run per version | 321, 627, 931 | 3 each | 0 | 0 | 100% each |

In 20 predefined Challenging pairs, the revised version won where the previous version failed to win in 9 pairs. The reverse happened in 4 pairs. The second and third groups tested only the revised version and were excluded from escape tuning. We counted 8 development games separately. Results varied considerably across batches and describe only this opening scenario. A shared seed cannot fix every unit trait, engine behavior or branch of a time-limited search.

Each game used a local copy of the original six-side scenario with its map, factions, enemy pursuit objectives and events intact. On Challenging, our side started with 100 gold and side 2 with 325, with a limit of 12 turns. The corresponding Normal settings were 120, 250 and 14. Following the original victory event, we required Konrad at `(1,1)`, Delfador still on the map and the game ending that turn. Handoffs counted in the denominator. Events after handoff never counted as Solver victories. The tests left user saves and desktop windows untouched.

Across 4,299 decisions on Challenging, the revised version took at most 51 ms on game openers, 1,630 ms on later turn openers and 403 ms on ordinary steps. The engine log's `PICK` times include board reads and communication and exclude animations. No timeouts or skips occurred.

- The [previous results](mission-before.csv) and [revised results](mission-after.csv) use the same opening seeds. See also the [independent retest](mission-check.csv) and [Konrad's routes by turn](mission-routes.txt). Routes use `turn=x,y` and omit turns without movement. The victory event confirms the final step.
- The [third group](mission-release-check.csv) and its [routes](mission-routes-check.txt) include three more checks on Normal. All reached the exit on turn 9.
- On turn 7 of seed 1705, Konrad detoured to `(5,15)` and Delfador moved to `(3,14)` to kill the assassin ahead. Konrad followed `(6,13)`, `(5,11)`, `(3,8)` and `(3,2)` and arrived on the last turn.
- On turn 11 of seed 1710, Konrad was still at `(1,8)` and reached only `(1,2)` on turn 12. The time estimate uses the minimum movement cost over known terrain. Blocked routes, zones of control and unused movement between turns can still make the predicted arrival too early.

### Decision changes in the tested build

1. [Campaign detection](https://github.com/t66sun/wesnothSolver/blob/af4debecf11cab6b9381915f0fd55e8af72330bb/src/campaign.lua) associated the designated character with the target hex. [Mission planning](https://github.com/t66sun/wesnothSolver/blob/af4debecf11cab6b9381915f0fd55e8af72330bb/src/mission.lua) calculated terrain costs backwards from the destination and subtracted them from the movement available this turn and in later turns. It used only visible units and known terrain.
2. With one turn or less to spare, Solver increased the weight on progress and accepted more risk. It prioritized reaching the exit immediately when possible. Otherwise it supplied up to three destination hexes for the main character. Escorts prioritized clearing those hexes and attacking blockers. This build still returned control at turn end if a protected character was in danger.
3. The [simulator](https://github.com/t66sun/wesnothSolver/blob/af4debecf11cab6b9381915f0fd55e8af72330bb/src/Escape.cs) tracked the character by unit index after movement and evaluated arrival, key character deaths and the deadline. Lua mission scoring remained available when board size or time prevented multi-turn simulation. Limitations included multi-stage events, switching characters during goals open to any unit, hidden exits and item puzzles.

## Hamlets under equal visibility

| Opponent | Visibility | Previous | Revised |
| --- | --- | ---: | ---: |
| Bundled reference AI | Fog on for both | 7/10 | 9/10 |
| Stock RCA | Fog off for both | 10/10 | 10/10 |

Seeds 262501–262505 corresponded to Loyalists, Rebels, Northerners, Undead and Drakes. Each faction played mirror matches from both seats with a 60-turn limit and shroud off. Both versions used identical duel weights. Escape planning was off on Hamlets. Variation in these samples cannot establish an improvement in ordinary duels. We verified opponents, visibility, deadlines and outcomes in the [previous](mission-duels-before.csv) and [revised](mission-duels-after.csv) logs. Across 5,820 decisions, neither batch recorded a timeout, fallback or skip.

## Dead Water opening scenario

We used the original HARD settings and 28 turns. A victory required Mal-Kevek's death and a reported win for side 1. Games that handed control back early because Kai Krellis or Cylanna was in danger are included. We used the same 12 seeds as the previous multi-turn tests, then added 1901–1906. The table covers the first 12 games.

| Variant | Wins | Losses | Handoffs |
| --- | ---: | ---: | ---: |
| Previous | 4 | 1 | 7 |
| [Escape planning only](mission-dw-initial.csv) | 2 | 1 | 9 |
| [Citizens capture villages while the main force holds forward villages](mission-dw-relief.csv) | 3 | 1 | 8 |
| [Prioritize magic users and reinforce keep defense](mission-dw-shore.csv) | 4 | 0 | 8 |
| [Add priestess support and concentrated attacks near the keep](mission-after.csv) | 5 | 1 | 6 |

The first revision performed worse here even with escape planning inactive. On the extra seeds, the [previous version](mission-dw-control.csv) won 1/6, [stronger keep defense alone](mission-dw-shore-check.csv) won 0/6, and adding priestess support won 1/6. Across the same 18 seeds, the previous version recorded 5 wins, 1 loss and 12 handoffs. The revised version recorded **6 wins, 1 loss and 11 handoffs**. There were 5 changes to a win and 4 changes from a win to a non-win. These samples informed the choice of strategy, so the one-win difference cannot establish a higher overall win rate. The revised version made 6,303 decisions. The longest ordinary step took 642 ms.

The defense rule applies only in `01_Invasion` with Kai Krellis as leader. It raises recruitment priority for Mermaid Initiates, sends leveled troops back first and raises the defender cap from 10 to 14. The leader stays on the keep to recruit when the risk of death is low. A priestess may move and cast near the keep if she is healthy, free of poison, safe from lethal retaliation and faces less than a 1% estimated chance of death from concentrated attacks next turn. On turn 9 of seed 1213, the priestess moved from `(21,9)` to `(24,11)`, killed a Walking Corpse and had 41 HP left.

We also tested [keeping defenders close to the keep and key characters](mission-dw-garrison.csv). That variant recorded just 3 wins, 4 losses and 11 handoffs in the same 18 games, so we dropped it.

## Versions and reproduction

The earlier version was based on `b22f144`. The first Challenging run, independent retest, Normal tests and Hamlets used the strategy from `d7bb334`. The third Challenging group and the Normal retest used `d9a5b4e`. Two subsequent changes affected only the Dead Water opening. Commit `af4debe` added priestess support. We compared the chosen defense strategy file by file with the Lua embedded in the final build. The `bench-campaign.ps1` script loaded scenario copies and Solver's planner into the local headless multiplayer engine. Coverage included strategy and outcome events. Desktop takeover, story choices and full campaigns were outside the scope of these tests.

Run the following commands from the repository root. The first verifies existing game tables. The rest start new headless games. To retest a previous version, use the scripts and executables from its commit. The `-Baseline` option disables parts of the search and cannot reproduce the previous release.

```powershell
./scripts/benchmarks/verify-missions.ps1
./scripts/benchmarks/bench-campaign.ps1 -Scenario HTTT -Difficulty HARD -Seed 1705 -Label verify
./scripts/benchmarks/bench-campaign.ps1 -Scenario DW -Difficulty HARD -Seed 321 -Label verify
./scripts/benchmarks/bench-vision.ps1 -Seed 262501 -Jobs 3
```
