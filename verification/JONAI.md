# Hamlets 1v1 · Stock game against JonAi

December 14–15, 2026, Wesnoth 1.18.8, offline. Stock game recorded 3 wins and 3 losses for a sample win rate of **50%**, winning 2/3 from the first seat and 1/3 from the second. All 6 sessions ran from the initial takeover through the result. A separate CLI comparison won 5/6. Each matchup swapped seats only once, so these results cannot establish a long-term win rate.

## Game results

The Stock game and CLI columns show the outcome and final turn. JonAi action counts come from actual `arena_bot` executions in the windowed games. Reconnects count only connections restored before the game ended.

| Game | Seed | Solver vs. JonAi | Solver moves | Stock game | CLI | JonAi actions | Reconnects |
|---:|---:|---|---|---|---|---:|---:|
| 1 | 2612151 | Undead vs. Loyalists | First | Win · 27 | Loss · 25 | 159 | 0 |
| 2 | 2612151 | Undead vs. Loyalists | Second | Loss · 23 | Win · 18 | 188 | 0 |
| 3 | 2612152 | Undead vs. Undead | First | Win · 29 | Win · 20 | 219 | 0 |
| 4 | 2612152 | Undead vs. Undead | Second | Loss · 40 | Win · 22 | 386 | 0 |
| 5 | 2612153 | Loyalists vs. Loyalists | First | Loss · 8 | Win · 24 | 48 | 0 |
| 6 | 2612153 | Loyalists vs. Loyalists | Second | Win · 14 | Win · 18 | 81 | 0 |

Game 4's screenshot showed the scenario end screen. The log recorded the end of turn 40. Our leader had disappeared from the last known hex (16,28), none of our 4 surviving units was a leader, and the enemy leader remained at (14,4). We recorded a loss. A board read failed at game end and the zoom shortcut went into the command bar. The only change after these six games was a safeguard for zoom restoration on exit. We checked it separately in a window with the command bar open.

## Replay checks

We included only completed friendly turns in each game's last autosave, for 133 turns in total. Actions after the last save were excluded. We aligned records by friendly turn, origin, target hex and order. See the [per-game data](jonai-stock.csv).

| Game | Through turn | Recruits matched | Attacks matched | Moves replayed / planned | Early stops | Auto-resumes | Unexplained replay commands | Timeouts in full game |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 | 26 | 21/21 | 63/63 | 172/174 | 9 | 0 | 0 | 0 |
| 2 | 21 | 12/12 | 39/39 | 84/86 | 7 | 0 | 0 | 1 |
| 3 | 28 | 19/19 | 61/61 | 170/174 | 13 | 0 | 0 | 0 |
| 4 | 38 | 20/20 | 73/73 | 157/158 | 11 | 0 | 0 | 0 |
| 5 | 7 | 9/9 | 11/11 | 33/36 | 3 | 0 | 0 | 0 |
| 6 | 13 | 13/13 | 23/23 | 83/84 | 1 | 0 | 0 | 0 |

- All 94/94 recruits matched by side, type and destination. All 270/270 attacks matched by attack hex, target and weapon number.
- Of 712 planned moves, 13 lacked a corresponding move record. Of the 699 matches, 44 stopped short of the requested destination. All 44 carried the game's early-stop flag. Auto-resumes count only turn-opening commands that continue from the previous turn's stopping hex toward the original destination. There were 0 unexplained moves.
- We recorded 1 decision timeout across six games. The slowest ordinary decision sent to the game took 616 ms. The budgets were 10 seconds for the game opener, 5 seconds for later turn openers and 1 second for ordinary steps. UI waits and animations were timed separately.

## Setup and reproduction

- We used `multiplayer_Hamlets`, the Default era, fog for both sides and a 60-turn limit. Each game used an isolated local profile. The English window used the default theme at 1152×768 with combat animations off. Wesnoth assigned Solver's side to a human. The test driver invoked Stock game takeover in `WesnothSolver.exe` built from `f4557f2`. It read and acted through temporary saves and the UI only. Debug, Campaign cheat and Finish manually were off. The result screen determined each outcome.
- JonAi came from the original `selected_teacher.zip` archive with SHA-256 `6b461de4e99303321b0119a7b88babd575c2d786500b28da4cb45d3c2bdabdb3`. We verified AI configuration loading, candidate action execution and the replay for every game. In Stock game, only the opponent loaded this extension.
- The CLI ran independently with the same map, seats, seed arguments and factions. Matching launch arguments cannot guarantee identical leaders, rolls or positions at every decision. The two sets of results remain separate.

The first command runs targeted window tests. The second checks the CLI setup for game 1. The targeted tests cover stale unit selection, changed recruit hexes, repositioning after combat, advancement dialogs in English and Simplified Chinese, and different weapons. The advancement test requires the same Skeleton with 38/39 XP to select the first option, advance to Revenant and allow another board read.

~~~powershell
./scripts/tests/test-stock.ps1 -Selection -Recruit -Advance -Weapons -Match -Turns 5
./release/WesDuel.exe play --map hamlets --vision fog --side 1 --faction Undead --enemy Loyalists --opponent JonAi --seed 2612151 --turns 60 --trace
~~~

Three diagnostic games on earlier builds are excluded from the reported results. The first two were wins on turn 17. The second reproduced one misplaced recruit. The third drew at the 60-turn limit. Reconnecting after turns 30 and 34 in that game led to two changes, refreshing coordinates on the same hex after combat and retrying board reads when turns change.
