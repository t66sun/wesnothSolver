# Decision engine integration tests

On December 15, 2026, we tested this build offline against the merged C# release `5e197a3` using Wesnoth 1.18.8. These tests cover the default Classic engine. They do not measure third-party engine strength or neural network inference speed.

## Decision parity

We recorded board observations and rule responses on Hamlets with Undead against Loyalists, fog on both sides and seed 32. In both test builds, the clock advanced by 1 ms every four reads to keep search progress repeatable. The shipping binaries use the real clock.

| Recording | Decisions | Total requests including rule queries | Differences at fixed search progress |
| --- | ---: | ---: | ---: |
| 8 consecutive turns | 67 | 125 | 0 |
| 6 turns with a fresh mid-game takeover at each step | 44 | 84 | 0 |

The continuous and fresh sessions used separate recordings. We compared the search inputs, rule queries and final action at each step. In a continuous replay with the real clock, the rule queries diverged at requests 49 and 51. Search cutoffs can change the selected move, and earlier moves can affect session memory and village reservations. The individual causes remain unresolved. Strict replay stops on a query mismatch to avoid feeding a recorded answer to a different question.

## Runtime overhead

We loaded both versions of the actual executables in PowerShell, warmed them up and timed them in alternation. The identical-input test measured Planner calls over two runs per executable. The fresh-takeover test ran once per executable and included session creation, parsing, rule requests, playback of recorded replies and the decision itself. Both measurements exclude game animations and screen capture.

| Test | Samples | Old mean | New mean | Old P95 | New P95 | Move changes vs. first old run (old / new) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| CLI, identical inputs | 134 | 98.11 ms | 98.16 ms | 275.76 ms | 274.19 ms | 8 / 8 |
| GUI, identical inputs | 134 | 99.38 ms | 97.02 ms | 279.29 ms | 274.43 ms | 0 / 0 |
| CLI, fresh takeover per step | 44 | 55.44 ms | 54.16 ms | 259.47 ms | 254.02 ms | 0 / 0 |
| GUI, fresh takeover per step | 44 | 56.60 ms | 52.45 ms | 274.69 ms | 261.46 ms | 1 / 1 |

We observed no clear performance regression in this sample. Equal counts can reflect changes at different steps or to different actions. Cold starts, machine load and search deadlines can all affect results.

## Reproducing the tests

```powershell
./scripts/tests/test-engine-replay.ps1
./scripts/tests/test-engine-replay.ps1 -FreshTakeovers -Turns 6 -Rounds 1
./scripts/tests/test-plugins.ps1 -WithGame
./scripts/tests/test-engine-settings.ps1
./scripts/tests/test-gui.ps1
```

To reuse a recording, pass the path printed by the first run to `-Replay` and keep the same `-FreshTakeovers` setting. Add `-TimeSession` for strict timing of a continuous session. The earlier commit must be available in the repository. Raw observations stay in the local `scratch/` folder.

The plugin tests used a standalone program to check recruitment mapping in Stock game, batched native rule queries, manual finishes, moves in an offline CLI game and fallback. The settings tests used an isolated directory to switch languages, engines and models across both windows. All tests ran without connecting to the official multiplayer server.
