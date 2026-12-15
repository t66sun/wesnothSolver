# Neural Arena

Neural Arena is an experimental [external engine](ENGINES.md). Its C++ executable scores actions on the CPU. The host still supplies the observation, answers legal-placement queries, validates orders and enforces the clock. Inference needs no Python installation, GPU, training data or separate inference runtime. [Evaluation and limitations](../verification/NEURAL-ARENA.md) cover the measured strength of the included checkpoint.

## Run locally

Use PowerShell 7.2 or newer, Visual Studio Build Tools with Desktop development with C++ and a Windows SDK that includes C++/WinRT. The scripts run from the repository root. Set `WESNOTH_EXE` to the local game path before running the integration tests.

```powershell
./scripts/neural/arena.ps1
./scratch/neural-arena/NeuralPractice.exe
```

The script builds the provider, installs the checkpoint and checks discovery, the stock adapter and an eight-turn headless game. `-WithDesktop` also runs the settings and practice test. The launcher uses local settings and selects Neural Arena with fallback disabled on first launch. Close that session before rebuilding the package. Use `-Model path/to/another.wsnn` to try another compatible checkpoint as `arena.wsnn`.

Keep the following files together under `scratch/neural-arena/engines/neural-arena/`. Use only trusted executables.

- `engine.json` declares the v1 process.
- `NeuralDemo.exe` is the x64 Arena build of the provider.
- `models/arena.wsnn` contains the trained tensors and optional scoring preferences.

The launcher loads the existing desktop assembly from `release/`. It expects the local directory layout. The test package stays outside the published ZIP.

## Inference

The `wesnoth.action.v3` schema starts with the 72 v2 features. It adds comparisons with the actor's alternatives, support for follow-up attacks, escape from exposure, village and route choices, army and leader condition, plus a small set of unit indicators for the Undead matchup. Other unit types share an indicator. These features describe a single side-visible observation. They do not include a seed, opponent inventory hidden by fog or the teacher's choice.

Each `wesnoth.deep.v1` JSON file supplies ordered `inputs`, the schema identifier, two to six dense `layers` and optional `tuning`. Matrices are output-major, each layer has a bias vector, hidden widths are at most 256, hidden activations use leaky ReLU with slope 0.05 and the last layer returns one scalar. The loader checks the input order, all dimensions, bounded finite parameters and a 4 MiB size limit. Scores are comparable within a decision. They are not win probabilities.

The default ranking uses the largest logit among legal candidates. The provider can ask the host about up to 32 high-ranked hires in one query. Optional preferences alter the score before selection. The opening preference covers a lone, unopposed leader on turn one. The mission preference bounds the effect of an unfamiliar end-turn logit and accounts for recruiting, escorting essential characters, escaping through a marked exit and reaching a visible enemy leader. That branch runs only on campaign boards.

```powershell
$pkg = (Resolve-Path ./scratch/neural-arena/engines/neural-arena).Path
$exe = Join-Path $pkg NeuralDemo.exe
& $exe --schema
python scripts/tests/test-neural-arena.py $exe
```

`--features` and `--score MODEL` read one JSON decision per line. Scores in the diagnostic dump are network outputs before optional preferences and native legality checks. `--pack INPUT OUTPUT` turns a Classic JSONL recording into a little-endian `WSN3` stream of feature rows and labels. The training and serving paths call the same extractor.

## Train a small reproduction

The separate training tools were tested with Python 3.12, NumPy 2.3.5 and PyTorch 2.9.1. A compatible CUDA installation is optional. CPU training is slower. Use a new output directory for each run. Training caches, trajectories and arena binaries belong under `scratch/`.

```powershell
$work = Join-Path $PWD scratch/example-arena
$tools = 'scripts/neural/arena'
$game = $env:WESNOTH_EXE
$null = New-Item -ItemType Directory -Path $work
./scripts/benchmarks/bench-neural.ps1 -Game $game -Collect -Output "$work/teacher" -Seeds (601..606) -Turns 30
$train = 601..605 | ForEach-Object { "$work/teacher/$_-1/choices.jsonl" }
python "$tools/dataset.py" $exe "$work/cache/train" --input @train
python "$tools/dataset.py" $exe "$work/cache/valid" --cap 0 --input "$work/teacher/606-1/choices.jsonl"
python "$tools/imitate.py" $exe "$work/cache" "$work/initial" --widths 128 96 48 --epochs 12
python scripts/tests/test-neural-learning.py
```

Split by game before caching. The cache rounds bounded inputs to signed bytes for memory efficiency. Training keeps every attack, hire, capture, end option and teacher action. It samples a mix of strong alternatives and random walking moves when the set is large. `--cap 0` keeps every option for validation. The trainer masks padding and optimizes one cross-entropy loss per position. It selects the epoch with the lowest held-out loss. The native checkpoint uses floating-point parameters and the provider evaluates full-precision features.

For campaign collection, add `-Examples "$work/campaigns/SEED/choices.jsonl"` to `scripts/benchmarks/bench-campaign.ps1` with a fresh numeric seed directory. The recorder publishes a file only for a completed victory or defeat with no skipped or timed-out action.

## Reinforcement learning

Build a separate training executable. Only this build can sample and write trajectories. Each game has an isolated user directory. The prepared arena saves the two-session host and a template for repeated local runs.

```powershell
$training = "$work/training/neural-arena"
./scripts/neural/build.ps1 -Deep -Rollout -Package $training
python scripts/tests/test-neural-arena.py "$training/NeuralDemo.exe" --rollout
Copy-Item "$work/initial/best.wsnn" "$training/models/start.wsnn"
./scripts/benchmarks/bench-neural.ps1 -Game $game -Package $training -Model start.wsnn -Prepare -Output "$work/arena"
$pool = "$work/arena/bin/engines/neural-arena/models"
python "$tools/league.py" "$work/arena" "$work/league" start.wsnn --prefix run --opponent start.wsnn --alternate --seed 701 --rounds 4 --pairs 4 --jobs 2
python "$tools/matches.py" "$work/arena" "$work/evaluate" run-04.wsnn --opponent classic --seed 801 --pairs 4 --turns 60 --jobs 2
```

- `--both` samples both sides of self-play. `--alternate` rotates self-play and a fixed opponent. With no rotation, `--opponent classic` trains against the built-in engine. Both seats rotate for each seed.
- Sampling uses a temperature-scaled distribution over the top legal actions. The training build records the sampled support, pre-action features, additive preferences and behavior scores. Greedy decisions provide state summaries. They do not receive a sampled policy gradient.
- The trainer checks the behavior checkpoint hash, decision count and C++ scores before any update. The return combines the terminal result, discounted by turn, with shorter-term changes in surviving material, village control and gold. Self-play adds a leader-health term. Classic provides no policy trace, so a completed match's two turn reports supply its economic labels.
- A ridge baseline is fitted across folds of whole seeds. PPO clips the sampled likelihood ratio on the recorded support, regularizes against a frozen reference and monitors KL divergence. Each round exports an ordinary CPU checkpoint. Only a deterministic match against fresh opponents measures playing strength.
- `calibrate.py` copies a checkpoint with named score preferences, for example `python "$tools/calibrate.py" "$pool/run-04.wsnn" "$pool/variant.wsnn" village=1.2 opening=1`. `adapt.py` can instead embed paired channels for specific feature combinations. Each pair implements a rectified linear adjustment through the existing hidden layers. `undead.json` is an example recipe. `--batches` fits a bounded natural-gradient adjustment using complete rollout directories and their original checkpoints.

The training settings are reproducible inputs. Multithreaded games, GPU kernels and time-bounded search can vary across runs. Keep per-game logs, seeds, split manifests and checkpoint hashes when comparing variants.

## Additional controls

Use `--replays DIR... --credit 1.35` with `imitate.py` to weight training decisions by the discounted win or loss of the seat that took the action. Each replay directory must contain complete mirror game folders, including `game.log` and `choices.jsonl`. The trainer checks seed and frame counts. This option leaves the validation loss unweighted. `replay.py A.wsnn B.wsnn combined.wsnn --ratio 0.5` embeds two compatible networks in one set of block-diagonal layers. The chosen widths must fit the provider limit.

To compare the same leaders against the default AI, use the fixed stock panel below. Omitting `-DefaultAI` from the first command gives a direct match against Classic. Both commands run each seed twice with seats reversed. The default AI has no Solver session, so its managed-order and latency fields are zero.

```powershell
./scripts/benchmarks/bench-neural.ps1 -Game $game -DefaultAI -Package $pkg -Model arena.wsnn -Output "$work/fixed-neural" -Seeds (901..904)
./scripts/benchmarks/bench-neural.ps1 -Game $game -DefaultAI -Classic -Output "$work/fixed-classic" -Seeds (901..904)
```

## Offline updates

The optional `awr.py` pass reuses completed PPO rounds. It checks each round's original checkpoint, episode count and native logits. All behavior models must be present next to the starting model. Use raw networks with no calibration for this pass. Per-round advantage estimates weight the logged actions exponentially. An additional KL penalty limits drift from the starting policy on the same recorded action sets. This is an offline training objective. The loss cannot establish which version plays better.

```powershell
$rounds = (Get-ChildItem "$work/league/round-*" -Directory | Sort-Object Name).FullName
python "$tools/awr.py" "$pool/run-04.wsnn" "$work/offline" @rounds --epochs 4 --lr .000023 --beta .75 --penalty 1.25
Copy-Item "$work/offline/epoch-04.wsnn" "$pool/offline.wsnn"
python "$tools/matches.py" "$work/arena" "$work/offline-test" offline.wsnn --opponent classic --seed 811 --pairs 4 --turns 60 --jobs 2
```

Use disjoint seeds for the games that choose a checkpoint and those that estimate its strength. The [training record](../verification/NEURAL-ARENA.md#training-record) gives the sizes, opponent schedule, step sizes and observed sample counts from this experiment.

## Manual preferences

[lanes.json](../scripts/neural/arena/lanes.json) encodes six small changes to the learned ranking. The first three reward captures with limited danger, short routes to villages and holding contested villages. The other three move fresh reserves forward, let ghosts attack isolated targets and send them to exposed flanks. For each entry the provider adds `gain × max(0, weights · features + bias)` through a pair of channels in every hidden layer. The original hidden units remain intact. A dense export includes the zero cross-connections, so six preferences increase the width of each hidden layer by 12.

```powershell
python "$tools/adapt.py" "$pool/offline.wsnn" "$tools/lanes.json" "$pool/lanes.wsnn"
python "$tools/calibrate.py" "$pool/lanes.wsnn" "$pool/ready.wsnn" opening=1 mission=1 pressure=1 screen=1
```

The example assumes that the parent network has no hidden layer wider than 244. The `opening` preference affects only the first unopposed recruit. The `mission`, `pressure` and `screen` preferences apply only in campaigns. Evaluate each change on complete matches, including reversed seats for duels.

### Reproduce the control without manual preferences

The installed checkpoint contains B10 and the six fixed preferences. You can reconstruct the exact PPO control in a separate file without retraining. Use Python with NumPy and an unused output path.

```powershell
$tools = 'scripts/neural/arena'
python "$tools/adapt.py" neural/models/arena.wsnn "$tools/lanes.json" ./scratch/ppo-control.wsnn --remove
Get-FileHash ./scratch/ppo-control.wsnn
```

The expected SHA-256 is `6b4f2dbd3e10e962d4ae6fa5af9b719e7be8c38b17de8242229eb31ceb00a0b3`. The command checks the full network by reapplying the supplied recipe before it writes the recovered policy. It keeps the opening and campaign settings. An incorrect recipe or a change to the extra channels fails the check. The default package stays untouched.

To try both models in the same practice window after building the package, copy the recovered control into the provider's `models` directory. Keep the filename `arena.wsnn` for the frozen candidate.

```powershell
Copy-Item -LiteralPath ./scratch/ppo-control.wsnn -Destination ./scratch/neural-arena/engines/neural-arena/models/ppo.wsnn
./scratch/neural-arena/NeuralPractice.exe
```

Choose **Neural Arena (C++)** in Settings and select `ppo.wsnn` for the PPO control or `arena.wsnn` for the manually adjusted policy. Refresh the list if the window was already open. Both checkpoints use the same executable. This extra control is optional and is excluded from the Windows release.
