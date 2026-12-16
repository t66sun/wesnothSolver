# Neural Value

[Results and limitations](../verification/NEURAL-VALUE.md) · [Model](../neural/models/value.wsnn) · [Previous engine](NEURAL-ARENA.md)

Neural Value is an optional C++ player for the existing [external engine protocol](ENGINES.md). The CPU provider loads a policy and a board evaluator from one JSON file. The player needs no Python, GPU or inference service at runtime. The host still supplies the visible board, validates actions and enforces the move clock.

## Try the checkpoint

Run these commands from the repository root in PowerShell 7.2 or later. Use Visual Studio Build Tools with Desktop development with C++ and a Windows SDK with C++/WinRT. Set `WESNOTH_EXE` to the game executable for the integration checks.

```powershell
./scripts/neural/arena.ps1 -Value
./scratch/neural-value/NeuralPractice.exe
```

The launcher loads the regular Solver assembly from `release/` and keeps preferences under `scratch/neural-value/`. It selects **Neural Value (C++)** and `value.wsnn` with fallback disabled on the first launch. The optional `-WithDesktop` check also exercises settings and practice play. Running the build script without `-Value` keeps the previous Neural Arena provider in its own directory. Both experiments stay outside the Windows release.

## How a decision works

1. The engine enumerates candidate actions using the same observation as earlier providers. The `wesnoth.action.v4` schema preserves the first 160 v3 features in order. The extra 64 cover faction and role, local forces, terrain, exposure and approximate combat outcomes. Alternating strikes stop at death. This simplified exchange cannot reproduce every weapon special.
2. A dense network with widths 224 → 192 → 128 → 64 → 32 → 1 ranks the candidates. A separate 16 → 48 → 24 → 1 network estimates the final score from gold, turn, time of day, visible units, village control, nearby threats and leader condition. A win is worth one point and a draw is worth half a point. The evaluator sees neither the random seed nor enemies hidden by fog.
3. In duels the engine projects one action at a time. It estimates changes in forces, leader safety and village ownership while holding enemy reach fixed. It adds `12 × (projected value − current value)` to the policy score. It dampens the projected change for a recruit by a factor of 0.35. These estimates do not simulate an enemy turn.
4. Campaigns use the new policy and the existing mission, protection and movement logic. The duel evaluator is disabled there. A campaign result cannot establish the effect of that evaluator.

The exported file has the `wesnoth.deep.v1` envelope and a `wesnoth.value.v1` block. Use the matching v4 executable. The launcher takes `-Model` to test a compatible file. `--schema`, `--score` and `--evaluate` on the provider expose the ordered feature names, policy outputs and adjusted scores for diagnostics.

## Reproduce the comparison

Use Python 3.11 or newer and a fresh run directory. The following commands prepare six mirrored rosters on Hamlets and run both seats of each seed. To run a smaller smoke test, lower `--pairs`. The strict host rejects missing replies and records schedules, hashes, per-game logs and results.

```powershell
$tools = 'scripts/neural/arena'
$work = 'scratch/value-check'
$pkg = 'scratch/neural-value/engines/neural-value'
$exe = "$pkg/NeuralDemo.exe"
New-Item -ItemType Directory -Path $work
./scripts/benchmarks/prepare-neural-mix.ps1 -Package $pkg -Model value.wsnn -Output "$work/mirrors"
python "$tools/matches.py" "$work/mirrors" "$work/v4" value.wsnn --mix --seed 90000 --pairs 18 --turns 60 --jobs 3
```

Recover the prior PPO policy from the versioned v3 model. For head-to-head games, extend its first weight matrix with 64 zero columns. This preserves its scores and leaves its value adjustment off. The previous checkpoint uses the same opening and campaign settings.

```powershell
python "$tools/adapt.py" neural/models/arena.wsnn "$tools/lanes.json" "$work/ppo.wsnn" --remove
$pool = "$work/mirrors/bin/engines/neural-value/models"
python "$tools/compose.py" $exe "$work/ppo.wsnn" "$pool/old0.wsnn"
python "$tools/matches.py" "$work/mirrors" "$work/direct" value.wsnn --mix --seed 90300 --pairs 12 --turns 60 --jobs 2 --opponent old0.wsnn
./scripts/benchmarks/prepare-neural-mix.ps1 -Package $pkg -Model value.wsnn -Output "$work/cross" -CrossFactions
Copy-Item -LiteralPath "$pool/old0.wsnn" -Destination "$work/cross/bin/engines/neural-value/models"
python "$tools/matches.py" "$work/cross" "$work/different" value.wsnn --mix --seed 90450 --pairs 15 --turns 60 --jobs 2 --opponent old0.wsnn
```

For the control against Classic, build the [v3 PPO package](NEURAL-ARENA.md#reproduce-the-control-without-manual-preferences). Repeat the first preparation and match commands with its package, `ppo.wsnn` and fresh output paths. The schedule indexes a template by seed modulo template count. `-CrossFactions` fixes two different factions in the physical seats and exchanges the policies. `-AllLeaders` can expand each setup to three leader choices. The optional `-IncludeDunefolk` was excluded from this evaluation because Classic failed to recruit with that roster in development.

## Train another checkpoint

The [Arena training guide](NEURAL-ARENA.md#train-a-small-reproduction) covers dependencies and the teacher file layout. Keep generated games outside the repository index. Use fresh output directories and whole seed groups for validation. Old trajectory files are local training inputs. They are unnecessary for inference or the comparison above.

- Collect Classic demonstrations with `bench-neural.ps1 -Collect` for each faction. Pack them with the v4 executable and `dataset.py`, using `--cap 112` for training and `--cap 0` for validation. The demonstration cache has 224 columns per candidate. Exclude incomplete games.
- Start from the recovered PPO control. Set its `tuning` object to `{}` and run `compose.py` without a critic to create `lift.wsnn`. The imitation trainer requires matching widths and a raw policy. Restore the fixed opening and mission settings after fitting.
- Train the evaluator with `critic.py pack` on completed rollout directories and `critic.py fit` on the resulting samples. Keep at most one sampled observation per player turn. The seed's final digit selects training (0–7), validation (8) or test (9). The evaluator is frozen during the policy updates.
- Use the actor alone when collecting the two PPO rounds. The first round samples both players in self-play. The second samples the learner against the frozen PPO control. Normalize generalized advantages with turn discount 0.969 and trace decay 0.8, then blend them with the existing return estimate at weights 0.6 and 0.4. Attach the evaluator to the final checkpoint for inference.

The following commands assume the packed cache, the raw `lift.wsnn`, complete rollout paths in `$rounds` and the mirror pool above. The [experiment record](../verification/NEURAL-VALUE.md) lists counts and seeds. Independent runs can produce different weights.

```powershell
python "$tools/critic.py" pack "$work/turns.npz" @rounds
python "$tools/critic.py" fit "$work/critic" "$work/turns.npz"
python "$tools/imitate.py" $exe "$work/cache" "$work/fit" --start "$work/lift.wsnn" --widths 192 128 64 32 --lr .00035 --epochs 26 --batch 96 --seed 7331 --dropout .025 --kind-weight 1 1 1.2 1.08 --fp32
python "$tools/calibrate.py" "$work/fit/best.wsnn" "$pool/ash.wsnn" opening=1 mission=.3 pressure=5 screen=1.35
python "$tools/league.py" "$work/mirrors" "$work/league" ash.wsnn --mix --prefix learned --opponent old0.wsnn --seed 72000 --rounds 2 --pairs 12 --jobs 4 --alternate --turns 38 --rate .7 --temperature .78 --lr .000058 --epochs 6 --kl-limit .014 --anchor-weight .045 --critic "$work/critic/critic.json" --decay .8 --value-mix .6
python "$tools/compose.py" $exe "$pool/learned-02.wsnn" "$work/new.wsnn" --critic "$work/critic/critic.json" --strength 12
```
