# Comparing search across scenarios

We ran the tests headless on 2026-12-12 with Windows x64 and Wesnoth 1.18.8. The table covers 27 games per version. Exploratory runs, short regression games and debugging sessions are excluded. Both versions used identical maps, difficulties, seeds and seats. Leaders, recruits and combat still varied with the same seed. This small sample cannot establish an overall win rate or isolate the effect of Monte Carlo search.

| Scenario | Original successes | Revised successes | Revised outcomes |
| --- | ---: | ---: | --- |
| Dead Water opening, HARD | 3/6 | 3/6 | 3 handoffs |
| Dead Water opening, NIGHTMARE | 0/3 | 0/3 | 3 handoffs |
| Heir to the Throne opening, NORMAL | 1/3 | 3/3 | All reached the signpost |
| Heir to the Throne opening, HARD | 1/3 | 1/3 | 2 games ran out of time after 12 turns |
| Hamlets 1v1 | 10/12 | 11/12 | Lost going first against Rebels |

In the [game records](rollout.csv), `base` denotes the campaign beam search at `09664cd` and the retained CLI duel build. The `new` rows use both executables built from `25d8b2c`. The revised version enables position scoring and Monte Carlo search by default, with new escort routing for signpost scenarios. The following SHA-256 hashes identify the two executables.

- `WesnothSolver.exe` · `5FD4A72DA2EE432B56052683146E7094BEA1F360165A8A6E638914F80FA28A4D`
- `WesDuel.exe` · `CE5FF51B9281707192C0467D43BD34B991A83DAAD0EA23B9B83BF3FD7CFB136F`

## Scenarios and opponents

- Both campaigns used the opening scenario from the local installation. The script loaded the map, factions, story triggers and difficulty settings into an isolated headless multiplayer engine. Lua collected available actions for our side and called the planner in the desktop executable. Wesnoth's AI controlled the other sides. These tests ran with the takeover window closed. AI control and advancement choices may differ from human saves.
- Each group used seeds 301, 607 and 911. In the first three Dead Water HARD games, the original version won 3/3 and the revised version won 2/3. We added 1213, 1511 and 1811 and retained all results. A win required both Mal-Kevek's death and a victory for side 1.
- In Heir to the Throne we checked three enemy sides, two allied Elvish sides and the protagonist's side. Reaching the exit triggers a scripted victory, and the engine sometimes omits the winning side number. We checked the victory event for Konrad at (1,1), Delfador still on the map, game completion on that turn and no defeat flag. The revised version arrived on turns 9, 10 and 9 on Normal. On Hard, Konrad died in both original losses. Both revised losses missed the deadline.
- `handoff` means Solver stopped when a character was in danger. Such games count as non-wins. We excluded results from turns the headless engine played after takeover ended. Exceeding the scenario turn limit counts as `defeat` even when the multiplayer engine also reports a draw.
- Hamlets used the original `multiplayer_Hamlets` scenario. The opponent was the fixed reference AI supplied by the user. Each of six factions played once per seat with seeds 18713 to 18718 and a 60-turn limit. Solver automatically chose Drakes against Rebels and Undead otherwise. This historical build read the entire board while the reference AI retained its own visibility rules. We checked configuration loading, actual reference AI actions and the reported winner for every match. Across the revised build's 12 matches, the opponent executed 1,508 actions.

## Resources and timing

| Revised scenario | Decisions | Requests with sampling data | Max game opener (ms) | Max later turn opener (ms) | Max ordinary step (ms) |
| --- | ---: | ---: | ---: | ---: | ---: |
| Dead Water | 2,883 | 2,292 | 81 | 172 | 231 |
| Heir to the Throne | 582 | 403 | 89 | 119 | 122 |
| Hamlets | 1,936 | 1,472 | 123 | 124 | 127 |
| Total or peak | 5,401 | 4,167 | 123 | 172 | 231 |

Campaign timing used the engine's `PICK` record before action submission. Hamlets used the CLI's `WD!` records with animations off and final result confirmation. The limits were 10,000, 5,000 and 1,000 ms. No comparison game recorded a timeout or skipped decision. The revised Hamlets CLI process reached a peak working set of 32.5 MiB. We measured the game separately. The PowerShell host's memory use during campaign tests cannot predict WinForms takeover memory.

Use the commands in the [README](../README.md#earlier-rollout-policy) to switch between the baseline and revised versions. Additional checks covered 40 native campaign regressions, move selection, short games on 8 maps and verification of historical logs against earlier binaries.
