# Stock game takeover tests

2026-12-14, Windows x64, Steam edition of Wesnoth 1.18.8. All games ran locally offline with isolated user data, settings and caches. We did not join the official server or another player's online room.

## How three approaches chose destinations

Each approach controlled six unit types from the same initial scenario on a 27×28 board. The six units started on row 5 and moved down their respective columns through continuous forest on rows 8 and 9. Units had no random traits, and the routes contained no villages or enemy zones of control. The goal was to reach the farthest hex in the same column this turn. After each move, the test program independently read the save and checked the destination and remaining movement against the two known forest rows and each unit's costs.

| Approach | Reached chosen hex | Correct farthest hex and remaining movement | Initial median selection time | Retest median |
|---|---:|---:|---:|---:|
| Vision and mouse | 6/6 | 6/6 | 278 ms | 277 ms |
| Saves and vision | 6/6 | 6/6 | 290 ms | 291 ms |
| Vision and independent simulation | 6/6 | 3/6 | 282 ms | 282 ms |

Neither vision-only approach could see saves before deciding. Timing started after the initial screen capture and stopped when a destination was chosen. Vision-only timing included selecting the unit and waiting for reachable hexes to appear. The hybrid timing included creating and parsing one save. All three excluded the remaining clicks, movement animation and independent verification. These small movement samples cannot predict full-game win rates.

Each cell below shows the actual destination row and remaining movement points.

| Unit type | Vision | Saves and vision | Vision and simulation |
|---|---|---|---|
| Heavy Infantryman | 8 / 0 | 8 / 0 | 8 / 0 |
| Spearman | 8 / 1 | 8 / 1 | 8 / 1 |
| Cavalryman | 9 / 0 | 9 / 0 | 9 / 0 |
| Elvish Fighter | 10 / 0 | 10 / 0 | 8 / 2 |
| Thief | 9 / 0 | 9 / 0 | 8 / 2 |
| Elvish Archer | 11 / 0 | 11 / 0 | 9 / 2 |

- **Vision** identifies reachable hexes from brightness changes before and after selecting a unit. It worked well for one unit. A full side requires selecting every unit and separately recognizing type, HP, attacks remaining and recruitment menus.
- **Saves and vision** reads the whole side from one temporary save. It filters the board through fog and shroud and requires matching unit colors on the minimap. It generates candidates from installed mainline unit data, runs the existing turn search and concentrated attack scoring, checks the screen and selected unit before acting, then reads the position again after one action. This is the default multiplayer method in the tested release.
- **Vision and simulation** estimated speed from horizontal reach, inferred terrain from color and classified infantry or cavalry by speed before running independent pathfinding. This simplified model underestimated some units' mobility. The results apply only to the tested prototype.

## Hamlets takeover

The opponent was the built-in AI. The first-seat run used Loyalists with the English UI. The second-seat run used Undead with the Simplified Chinese UI. Both sides had fog on. The script checked automatic recruitment, movement, attacks, ending turns, seat identity after turn changes, temporary file cleanup and ordinary replay commands. Leaders, combat outcomes and action counts can vary across runs.

The final retest used a 1152×768 window and accelerated animations. We stopped both games at the start of turn 7. Both autosave replays contained movement, recruitment, attack and end-turn commands. We found no debug Lua or custom commands. Neither exit left behind Solver temporary saves or add-ons.

| Seat | Friendly turns completed | Confirmed actions | Median ordinary decision | Longest ordinary decision | Timeouts |
|---|---:|---:|---:|---:|---:|
| First | 6 | 46 | 283 ms | 297 ms | 0 |
| Second | 6 | 77 | 285 ms | 315 ms | 0 |

In an early test, an extra click on a friendly unit while clearing the selection moved the leader out of the castle. Solver lost on turn 11. We removed the click and added a screen check for the selected unit before clicking the destination. Tests also showed that interrupted scouting could stop short and that a save taken during normal animation could briefly omit a moving unit. Solver now waits for the minimap to show the landing hex, reads a fresh snapshot and recalculates from the actual position.

A separate 1920×1080 test with normal animations used the release GUI assembly and reached turn 5. The first four turns produced 30 decisions, 28 confirmed. Two candidates lacked execution confirmation. The test process peaked at about 83 MiB including the driver and excluding the game. Decision timing includes normal save reads and search. Animation, opponent wait time and mouse and keyboard execution are separate. Ordinary steps exclude turn openers. Recalculation after a skipped candidate can reuse the previous board.

## Reproduction

Run from the repository root in PowerShell 7.2 or later. Desktop cases require a visible game window. Keep the game in the foreground during testing.

```powershell
./scripts/build.ps1 -IfNeeded
./scripts/tests/test-stock.ps1
./scripts/tests/test-stock.ps1 -Compare -Match -Turns 6
./scripts/tests/test-stock.ps1 -Match -Animations -Turns 4
./scripts/tests/test-gui.ps1 -SwitchOnly
```

Run `-Compare` and `-Match` separately if desired. With only a game path or no switches, the script tests save filtering, seats, movement and attacks. Use `-Game` to set the game path. Custom map mechanics, nonstandard themes, remapped shortcuts and online server behavior still require separate testing.
