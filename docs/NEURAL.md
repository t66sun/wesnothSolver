# Neural action scoring

Neural Demo is a development example of [engine protocol v1](ENGINES.md). It learns to rank individual actions from Classic demonstrations. It uses the same C++ feature extractor in training, evaluation and play. The production hosts, Classic search and Windows release package are unchanged. The demo runs on the CPU.

## Neural Arena

[Neural Arena](NEURAL-ARENA.md) adds a 160-feature observation, a deeper CPU policy and offline training with recorded self-play. Its `wesnoth.deep.v1` checkpoints require the Arena build. The earlier providers keep their own schemas. See [evaluation details](../verification/NEURAL-ARENA.md).

## Neural Hamlets

[Neural Hamlets](../neural/models/hamlets.wsnn) is a second developer package with a trained model. It uses the same CPU toolchain and protocol as Neural Demo. The C++ executable does inference. Solver still launches an external process and validates its orders. No changes to the installed game, host settings or release files are required.

```powershell
./scripts/neural/hamlets.ps1
./scratch/neural-hamlets/NeuralPractice.exe
```

The local launcher uses `scratch/neural-hamlets/engines/neural-hamlets/` and starts with fallback disabled on first use. The package contains `engine.json`, `NeuralDemo.exe` and `models/hamlets.wsnn`. Keep all three together. Run `./scripts/neural/hamlets.ps1 -NetworkOnly` to rebuild this package with just the learned ranking. Rerun the default command to restore the assisted variant. Close the test session before rebuilding.

### What it learned

We recorded 34 Classic games against stock AI and both sides of 10 Classic mirror games on Hamlets. Every training side used Undead. Each board has a separate teacher label. The model has 72 inputs, 40 tanh neurons and one linear score per action. The weights contain 2,960 parameters in the existing `wesnoth.mlp.v1` file format. The tactical input schema `wesnoth.action.v2` belongs to the provider. The host protocol remains v1. A mismatched schema fails to load.

The first 32 inputs match the original feature table below. The additional inputs are defined in [tactics.hpp](../neural/tactics.hpp). Run `NeuralDemo.exe --schema` to see their exact order.

| Indices | Information |
| --- | --- |
| 32–39 | Kill and death estimates, expected damage, retaliation, cost exchange, available attackers and attack range |
| 40–47 | Alignment now and next turn, advancement, poison, regeneration, missing health, scout role and speed |
| 48–55 | Village ownership, healing, departure, enemy adjacency, terrain-weighted progress and competition for villages |
| 56–63 | Enemy distance, pursuit, movement toward home, keep, exposure, local support, front and fog |
| 64–71 | Composition, recruitment lane, scout coverage, legal candidates before native validation, leader threat, army size and goal distance |

The neural score comes from a single observation. Combat estimates use hit probabilities, damage resistances and a capped binomial distribution. They approximate the exchange and can miss specials, strike order and early kills. The default engine adds [planning rules](../neural/plans.hpp) to the score relative to ending the turn. These account for routes, support, combat exposure, critical characters and a marked escape hex. The early duel opening uses the network alone. The code assumes a single marked campaign exit belongs to the leader. Other objectives and multiple exits require caution. No campaign was in the training set. The off-line `--score` and `--evaluate` commands always report raw neural scores.

### Reproduce a training run

Use a fresh output directory. `-Collect` creates new games and a data directory. Omit it to reuse previously collected JSONL files. The published model was trained with Adam for ten epochs with seed 3418. Fitting preserves the selected action and tactical alternatives and samples up to 96 ordinary move negatives on large boards. Validation scores every candidate. The [training script](../scripts/neural/train-hamlets.ps1) records separate metrics for stock and mirror demonstrations. Fresh game collection can give different labels with the same seed.

```powershell
./scripts/neural/build.ps1 -Tactics
./scripts/neural/train-hamlets.ps1 -Collect -Data scratch/hamlets-data -Output scratch/hamlets-fit -Game $env:WESNOTH_EXE
```

To repeat the matches, run the default build and use the package directory. The mirror harness swaps seats for each seed. Its private era fixes the commander while keeping the installed faction roster. Each side chooses its own recruits. Campaign tests adapt only the opening scenario to a local headless match. They retain that scenario's victory events, gold, other sides and turn limit. They do not advance the campaign or carry units forward.

```powershell
./scripts/neural/hamlets.ps1
$package = './scratch/neural-hamlets/engines/neural-hamlets'
./scripts/benchmarks/bench-neural.ps1 -Package $package -Output scratch/hamlets-repeat -Game $env:WESNOTH_EXE -Seeds (17201..17204)
foreach ($seed in 19201..19205) {
    ./scripts/benchmarks/bench-campaign.ps1 -NeuralPackage $package -Scenario DW -Difficulty NIGHTMARE -Seed $seed -Label Repeat
    ./scripts/benchmarks/bench-campaign.ps1 -NeuralPackage $package -Scenario HTTT -Difficulty HARD -Seed $seed -Label Repeat
}
```

See the [match report](../verification/NEURAL-HAMLETS.md) for test conditions, individual results, limits and reproducibility checks.

## Run the demo

Use Windows x64, PowerShell 7.2 or later, .NET Framework 4.8, MSVC x64 Build Tools with desktop C++ support, a Windows SDK with C++/WinRT and a local Wesnoth installation. The tested setup used Visual Studio 2022 Build Tools and Wesnoth 1.18.8. Set `WESNOTH_EXE` if the installation is outside the usual locations. Run from the repository root.

```powershell
./scripts/neural/demo.ps1
./scratch/neural-demo/NeuralPractice.exe
```

The script compiles the native engine and checks the feature and model contracts. On the first run it records three headless Classic games for training and a fourth game for validation. It trains a model, evaluates it, checks discovery and the Stock game adapter, and runs a short CLI match with fallback disabled. A subsequent run keeps the existing model. Pass `-RunName neural-second` to train in a new folder or `-WithDesktop` to also test both settings windows and a short practice match offscreen.

The local launcher loads the practice window from `release/WesnothSolver.exe`. It starts with **Neural Demo (C++)**, **demo.wsnn** and automatic fallback off. Click **Start match** to play. Use the gear to switch models. Preferences live in the demonstration folder. The launcher depends on the checkout's directory layout.

```text
scratch/neural-demo/
  NeuralPractice.exe           Local launcher for the existing practice UI
  engines/neural-demo/
    engine.json                External engine manifest
    NeuralDemo.exe             Native x64 engine, trainer and evaluation tool
    models/demo.wsnn           Learned weights
  training/<run-id>/           Observations, choices and metrics from a fresh run
```

Only the `engines/neural-demo/` folder is the plugin. The Solver installation scans its own adjacent `engines/` directory. This setup keeps all generated files under `scratch/` and leaves the regular engine list and Windows ZIP alone. A model file alone cannot start an external engine. No Python, GPU, ONNX Runtime or additional JSON library is needed.

## Feature contract

[features.hpp](../neural/features.hpp) defines `wesnoth.action.v1`. For a protocol v1 `decide` observation, `candidates(board)` returns a sequence of pairs. Each pair contains a protocol action and a 32-element float32 vector. The model consumes one row at a time. Higher scores rank first. There is no fixed board size, faction vocabulary or global action index. Hex distance uses the same one-based odd-column coordinates as the host.

The following table uses zero-based indices. Boolean values are 0 or 1. Numeric ratios are clipped to [-1, 1]. A missing actor, target or denominator contributes zero unless specified below. The exact key order is available through `--schema`. Changing a definition or reordering inputs requires a new schema ID.

| Index | Input | Encoding |
| ---: | --- | --- |
| 0–4 | `end`, `move`, `attack`, `recruit`, `recall` | One-hot action kind |
| 5 | `gold` | Available gold / 200 |
| 6 | `time_of_day` | Current lawful bonus / 50 |
| 7 | `turn_fraction` | Current turn / turn limit |
| 8 | `fog` | Fog enabled |
| 9–10 | `own_units`, `visible_enemies` | Unit counts / 32, excluding statues and allied sides |
| 11 | `actor_health` | Current HP / max HP, or 1 for a hire |
| 12 | `leader` | Acting unit can recruit |
| 13 | `level` | Actor or hire level / 5 |
| 14 | `cost` | Actor value, recruit price or recall fee / 100 |
| 15 | `max_hp` | Actor max HP or roster HP / 100 |
| 16 | `moves_left` | Remaining movement / speed |
| 17 | `travel` | Hex distance from origin to destination / speed |
| 18 | `progress` | Decrease in distance to the goal / 10. Hires start at the home hex for this calculation. |
| 19 | `village` | Destination is a village |
| 20 | `capture` | Moving onto a visible neutral or enemy village |
| 21 | `keep` | Destination is a keep |
| 22 | `defense` | Actor's evasion on the destination terrain / 100 |
| 23–24 | `support`, `adjacent_enemies` | Other friendly or enemy units adjacent to the destination / 6 |
| 25 | `exposure` | Visible enemies that can stand next to the destination / 8 |
| 26 | `power` | Listed damage × strike count / 100 |
| 27 | `ranged` | Selected attack is ranged |
| 28–30 | `target_health`, `target_leader`, `target_cost` | Target HP fraction, leader flag and cost / 100 |
| 31 | `hit_chance` | One minus target terrain evasion as a fraction, before weapon specials |

The goal is the signpost when present, then a visible enemy leader, then the known keep farthest from the starting hex. The friendly leader's current hex substitutes for a missing starting hex. Observations use side-relative ownership. A fogged village never produces the capture bonus. The engine has no access to hidden units or future game rolls.

## Model contract

Implement `wsnn::Scorer::score(const Features&) const` to supply another C++ backend. The built-in example [Mlp](../neural/model.hpp) computes a single logit per action. The native worker loads the selected filename once per session. An empty filename selects `demo.wsnn`. This worker understands only its own `.wsnn` format. An ONNX or PyTorch backend would need its own loader.

A `.wsnn` file is a UTF-8 JSON object up to 1 MiB. The input count is 32. The hidden width H can range from 1 to 128.

| JSON field | Required value or shape |
| --- | --- |
| `format` | `wesnoth.mlp.v1` |
| `schema` | `wesnoth.action.v1` |
| `inputs` | All 32 names in the exact order from `--schema` |
| `weights` | H rows of 32 input weights each |
| `bias` | H hidden biases |
| `output` | H output weights |

For each hidden unit h, activation is `tanh(dot(weights[h], x) + bias[h])`. The final score is the dot product of `output` and the activations. A constant output bias would cancel when ranking actions. The loader rejects non-finite parameters, absolute values above 1,000, wrong dimensions and incompatible feature declarations. The trainer uses H = 16, for 544 learned parameters.

[The engine](../neural/engine.hpp) scores ending the turn, affordable hires on connected castle hexes, moves to empty reachable hexes and attacks from the current or reachable hexes. A single rule batch checks up to 32 hires that outrank the best other action. The first legal hire wins. If none qualifies, the highest other action wins. The host validates the order again. Each decision considers at most 32,768 candidates. A malformed model or excessive candidate count fails the session, so use `--strict-engine` when measuring it.

## Collect, train and evaluate

```powershell
$engine = './scratch/neural-demo/engines/neural-demo/NeuralDemo.exe'
$run = "scratch/learn-$(Get-Date -Format yyyyMMdd-HHmmss)"
./scripts/neural/build.ps1
./scripts/neural/collect.ps1 -Output "$run/train" -Seed 373 -Turns 10
./scripts/neural/collect.ps1 -Output "$run/test" -Seed 957 -Turns 9 -Side 2
& $engine --schema
Get-Content "$run/train/choices.jsonl" -First 1 | & $engine --features
& $engine --train "$run/next.wsnn" 30 261215 "$run/train/choices.jsonl"
& $engine --evaluate "$run/next.wsnn" "$run/test/choices.jsonl"
Get-Content "$run/test/choices.jsonl" -First 1 | & $engine --score "$run/next.wsnn"
```

To try a new model, copy it under a fresh name into the demonstration package's `models/` directory and click **Refresh** in engine settings. End the current session before switching.

- The [recorder](../neural/RecordClassic.cs) builds a separate offline test host from the current Solver source. It wraps Classic, waits for the last rule batch, and reuses the external engine's observation serializer. Reflection is confined to test tooling. If host internals change, rerun `./scripts/tests/test-neural-data.ps1`.
- Each UTF-8 JSONL row is a side-visible `decide` observation with `protocol=1` and a `choice` object containing the teacher action. The transport ID and time budget are unnecessary for offline examples. Labels stay separate from the encoder inputs. Collection uses fresh output paths. An incomplete game leaves a partial file outside the training set.
- `--features` reads one observation per line and emits `schema` and `rows`. Each row contains `action` and `x`. `--score FILE` adds `score`. These offline commands have no rule-query peer.
- `--train OUT EPOCHS SEED DATA...` trains with Adam and one softmax cross-entropy loss per board. The trainer shuffles boards each epoch. The demo uses 30 epochs, a 0.006 learning rate and seed 261215. It accepts multiple input files, rejects unreachable labels and caps the in-memory dataset at two million candidate rows. Choose a fresh output filename.
- `--evaluate MODEL DATA...` reports example count, total candidates, mean cross-entropy and exact top-choice agreement. Use a different game for validation. Fixed input rows and the same toolchain allow deterministic retraining. Repeating game collection can change the positions.

This example ranks one action at a time. It does not implement Classic's multi-turn search, tactical simulation or campaign protection. Use it for offline integration tests. See the [validation report](../verification/NEURAL.md) for results and limitations.
