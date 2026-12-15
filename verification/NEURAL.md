# Neural engine integration results

December 15, 2026 · Windows x64 · Wesnoth 1.18.8 · Visual Studio 2022 Build Tools · Windows SDK 10.0.26100.0

The goal was to verify that a trained model could select and execute orders through the existing Solver. The test used an external C++ process and the unchanged desktop and CLI hosts from `5cb5979`. The generated package remains local. See the [feature contract and training instructions](../docs/NEURAL.md).

## Demonstrations and learning

Classic played against the stock opponent with fog on for both sides. We kept the fourth game out of training.

| Role | Map | Seed | Seat | Solver vs. opponent | Turn limit | Decisions |
| --- | --- | ---: | ---: | --- | ---: | ---: |
| Training | Hamlets | 32 | 1 | Undead vs. Loyalists | 11 | 67 |
| Training | Ruined Passage | 87 | 2 | Rebels vs. Drakes | 11 | 80 |
| Training | The Freelands | 36 | 1 | Loyalists vs. Undead | 10 | 83 |
| Validation | Hamlets | 71 | 2 | Undead vs. Undead | 9 | 72 |

The 32 → 16 → 1 network trained for 30 epochs on 230 decisions and 72,989 candidates in about 3.3 seconds including dataset loading. Mean training cross-entropy fell from 5.4423 to 1.9738. The model matched 98/230 training choices and 21/72 validation choices. The validation set contained 25,830 candidates with mean cross-entropy 2.8492. These counts measure agreement with Classic. They cannot predict match outcomes.

The local `demo.wsnn` was 7,111 bytes with SHA-256 `3464CB45A6A2DA0503DCEE5669B90F1AB0FD8B553C10245E164104A6D8698463`. Retraining on fixed test examples produced identical bytes. A separate run from an empty directory collected 244 training decisions and 69 validation decisions with the same game parameters. That model completed a separate eight-turn smoke game. Match randomness and time-limited teacher search can change the underlying examples.

## Full games

We ran four offline games with a 60-turn limit, fog on both sides and `--strict-engine`. Seats 1 and 2 tested explicit model selection and default model loading respectively. Each game ended with a loss. The small model frequently recruited similar units and took risks with its leader. This test establishes that the engine runs through game completion. It provides little evidence for competitive strength.

| Map | Seed | Seat | Solver vs. opposing faction | Opponent | Result | Steps | Max ordinary step |
| --- | ---: | ---: | --- | --- | --- | ---: | ---: |
| Hamlets | 401 | 1 | Undead vs. Loyalists | Stock | Loss on turn 19 | 94 | 29 ms |
| Hamlets | 402 | 2 | Undead vs. Undead | JonAi | Loss on turn 11 | 61 | 28 ms |
| Ruined Passage | 403 | 2 | Drakes vs. Rebels | Stock | Loss on turn 18 | 95 | 38 ms |
| The Freelands | 404 | 1 | Loyalists vs. Undead | JonAi | Loss on turn 15 | 68 | 29 ms |

All four result lines reported `engine=neural-demo active=neural-demo engine_fallback=0 skipped=0` and `over=0`. JonAi executed 94 and 101 candidate actions in its two games. The 318 decisions included 36 recruits, 103 moves, 117 attacks, 61 end-turn commands and one terminal record. The mean CLI step took 19.4 ms.

| Decision | Count | Maximum | Limit |
| --- | ---: | ---: | ---: |
| Game opener | 4 | 124 ms | 10,000 ms |
| Later turn opener | 58 | 43 ms | 5,000 ms |
| Ordinary | 256 | 38 ms | 1,000 ms |

The native executable occupied 418,816 bytes. In a separate replay of 72 recorded validation observations, the worker's peak working set was about 11.7 MiB. This measurement excludes the GUI, CLI and Wesnoth. The replay supplied positive answers to recruit queries for timing. The full games used real rule responses.

## Additional checks

- A one-unit network scored a village capture at `2 × tanh(1)`. Two different model files changed the order on an identical position. Tests rejected invalid versions, input names, dimensions, incomplete files, missing models and impossible labels.
- A Stock game adapter fixture resolved the selected recruit to a Skeleton on hex 1002. This checks command mapping on a constructed board. Live screen recognition and online play were outside scope.
- The takeover settings window discovered the package, retained the model on refresh and saved strict mode. The practice window restored those settings and completed three consecutive offscreen matches. The separate local launcher opened and exited without changing the regular engine preferences.
- All smoke games, validation replays and Classic demonstrations are separate from the four full matches.

Run the checks from the repository root. The desktop check uses offscreen WinForms windows. The game checks use local headless Wesnoth.

```powershell
./scripts/neural/demo.ps1 -WithDesktop
./scripts/tests/test-neural-data.ps1
./scripts/tests/test-neural.ps1
./scripts/tests/test-neural-host.ps1 -WithDesktop
```
