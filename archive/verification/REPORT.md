# WesDuel test report

On 2026-12-12 we ran the Steam edition of Wesnoth 1.18.8 headless on Windows x64. The release build recorded **23 wins and 1 loss (95.8%)** against the reference algorithm in the supplied archive. All 4,958 decisions met their deadlines.

## 24-game retest

| Map | First seat | Second seat | Total |
| --- | --- | --- | --- |
| Caves of the Basilisk, two sides | 6 wins | 6 wins | 12 wins |
| Stock Ruined Passage | 5 wins, 1 loss | 6 wins | 11 wins, 1 loss |
| Total | 11 wins, 1 loss | 12 wins | 23 wins, 1 loss |

On each map, Solver played both seats against Loyalists, Rebels, Northerners, Undead, the Knalgan Alliance and Drakes. Each pair shared an engine seed. We used 12 seeds from 90531 to 90542 and a 60-turn limit. The native engine determined every outcome. The [test plan](final/panel.csv), [results](final/results.csv), [audit output](final/audit.txt) and [raw logs](final/) are preserved.

**Scope.** This version read information under fog and selected its faction after learning the enemy faction. It chose Drakes against Rebels and Undead otherwise. The reference AI kept its own visibility and recruitment logic. Caves of the Basilisk retained the original terrain and starting villages for the second seat. Removing the hidden statue side made the opponent use its duel branch. These results cover only those settings, with one game per map, opponent and seat combination.

The only loss was [90542-1](final/90542-1.log), going first against Drakes on Ruined Passage. Village counts stood at 5 to 11 on turn 9. On turns 11 to 12, the Revenant leader retreated toward the edge of the map while an enemy Drake Burner remained nearby. Wesnoth declared a victory for seat 2 on turn 12. The following command repeats those settings. An engine seed cannot guarantee identical leaders or combat sequences.

```powershell
.\release\WesDuel.exe play --map ruined --enemy Drakes --side 1 --seed 90542 --trace
```

## Timing and resources

| Decision | Count | Limit | Observed maximum |
| --- | ---: | ---: | ---: |
| Game opener | 24 | 10,000 ms | 189 ms |
| Later turn opener | 495 | 5,000 ms | 213 ms |
| Ordinary step | 4,439 | 1,000 ms | 312 ms |

The mean was 35.85 ms per step, with 95% finishing within 70 ms. The logs recorded 0 timeouts, 0 communication fallbacks and 0 executions without a state change. Timing included evaluation, round-trip communication and execution. Ending a turn counted as one step. Engine loading and opponent time were excluded. When a winning attack ended the Lua callback early, the executable measured the interval between the decision-start and winner messages.

- The executable was 105,984 bytes and its peak working set reached 32.5 MiB. Dividing total executable CPU time across 24 games by the summed game process durations gave an average of about 0.017 logical cores.
- The highest per-turn sample of the game process's peak working set was 161.6 MiB. This included the engine, Lua code for both AIs and game data. The executable CPU measurement excludes Lua calculations in Wesnoth.
- The retest ran 3 games concurrently, sometimes alongside other development checks. Memory figures are per process. Normal operation runs one match at a time.

## Build and opponent verification

The release executable had SHA-256 `1B0A1967ECB20CC2E97A08EC052C94ABDC0C86538986C4ADFAEDEB5E60845CE6`.

The embedded `selected_teacher.zip` had SHA-256 `6B461DE4E99303321B0119A7B88BABD575C2D786500B28DA4CB45D3C2BDABDB3`, matching the [original delivery notes](../../delivery/search_teacher_20261107/README.md). The program checked that the engine loaded the intended configuration and executed `arena_bot`. The retest recorded 3,426 opponent candidate actions.

## Additional checks

The following results are separate from the 24-game retest.

- [Two early rounds](early-runs.txt) yielded 5 wins and 1 loss, then 10 wins, 1 loss and 1 draw. The [previous complete version](duels/audit.txt) recorded 18 wins, 5 losses and 1 draw. After changes to village defense, recruitment and risk assessment under cover, the release candidate recorded 8 wins in the [village defense trial](defense_trial/results.csv). Seeds and settings varied between rounds.
- The [default command](default-play.log) won on turn 15 going first against Loyalists on The Freelands. Both [games from opposite seats](maps-extra/README.md) against Loyalists on the original statue scenario were wins. Two other games in the extra queue were interrupted after launch and produced no results.
- [Functional tests](final/smoke.txt) covered 9 decision cases, the embedded archive hash, 5 invalid arguments and 8 map entry points. Two-turn games checked startup and action execution.

## Local verification

Run these commands in PowerShell 7 at the repository root. The first two check the existing program and test records. The last two rerun the same matchups. Use a new output directory. Runtime depends on the machine.

```powershell
.\scripts\tests\test.ps1
.\archive\scripts\verify.ps1
.\archive\scripts\bench.ps1 -Jobs 3 -Seed 90531 -Output verification/retest
.\archive\scripts\verify.ps1 -Directory verification/retest
```
