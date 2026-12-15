# Neural Arena evaluation

December 16, 2026 · Wesnoth 1.18.8 · Windows x64 · CPU inference

**Neural Arena won 44, lost 55 and drew one of 100 games against Classic.** The first eight games finished 5–3. The independent extension reduced the aggregate score to 44.5%. The model won 25 of its 50 first-seat games and 19 of its 50 second-seat games. These runs show a large gain over the previous neural package and leave parity with Classic uncertain.

[Try the model](../docs/NEURAL-ARENA.md#run-locally) · [Primary and replication games](neural-arena-games.csv) · [Extension](neural-arena-extension.csv) · [Matched controls](neural-arena-controls.csv)

## Direct results

All direct games below are Undead mirrors on Hamlets with Revenant leaders, fog on both sides, 100 starting gold and a 60-turn limit. Each seed appears once in each seat. Counts are wins / losses / draws from the neural side. A draw is worth half a point.

| Panel | Seat 1 | Seat 2 | Combined | Points per game |
| --- | --- | --- | --- | ---: |
| Primary, 8 | 3 / 1 / 0 | 2 / 2 / 0 | 5 / 3 / 0 | 62.5% |
| Replication, 32 | 9 / 6 / 1 | 7 / 9 / 0 | 16 / 15 / 1 | 51.6% |
| Extension, 60 | 13 / 17 / 0 | 10 / 20 / 0 | 23 / 37 / 0 | 38.3% |
| **All 100** | **25 / 24 / 1** | **19 / 31 / 0** | **44 / 55 / 1** | **44.5%** |

The approximate 95% bootstrap interval for points per game is 34.5%–54.5%. We resampled 50 complete seed pairs with replacement 20,000 times using Python's `random.Random(2416)`, then took the 2.5th and 97.5th percentiles. The interval covers even play as well as a substantial disadvantage. It applies to this matchup and does not measure other factions or campaign performance.

### First 40 paired games

On seeds 51001–51020 the selected model scored 21 / 18 / 1, the supervised Beta control scored 15 / 24 / 1 and the original [v2 provider](NEURAL-HAMLETS.md) scored 1 / 39 / 0. In the opening eight these were 5 / 3 / 0, 3 / 5 / 0 and 0 / 8 / 0 respectively. The original experimental v2 package had previously scored 1 / 7 / 0 on different seeds. The earlier result and this reproduction are separate samples.

### Time and memory

The 100 direct games accounted for 19,048 Neural Arena orders. The 16,380 ordinary decisions with an execution callback had a median of 42 ms, a 95th percentile of 66 ms and a maximum of 105 ms. The largest turn-opening and game-opening times were 118 and 400 ms respectively. Across the 126 candidate games in the direct, default AI and campaign panels, the three maxima were 146, 157 and 400 ms. The 22,608 orders completed without a deadline violation, skipped order or engine substitution.

A killing blow can end the scenario before the final execution callback. The host timed the final response in those cases. The 44 such replies in the direct games have no execution latency sample. The largest measured provider reply across all 100 games was 384 ms. The measured limits are 1 second for ordinary orders, 5 seconds for turn openings and 10 seconds for the very first order. The tests used headless play without animation delays.

A Windows process sampler read the provider's peak working set every 400 ms in the first eight games. The median and largest observed per-process peaks were 30.42 and 30.43 MiB. The last observed CPU counters summed to approximately 24 ms per decision. Sampling can miss the final part of a process lifetime. These figures cover the C++ provider alone. The host, Wesnoth and the Python training tools run separately.

## Scope

The experimental engine uses one external CPU process per player. It ranks the actions in the v1 observation. The optional campaign and opening preferences are part of the external package. The shipped Classic engine, observation protocol and desktop settings are unchanged.

## Evaluation plan

Choose one checkpoint and its calibration before the final games. Record both SHA-256 digests before the first held-out launch. Keep the first eight head-to-head games separate from the replication. Count draws explicitly. An interrupted match, missed deadline, skipped action or engine substitution invalidates a game and must be reported separately.

| Group | Seeds | Games | Conditions |
| --- | --- | ---: | --- |
| Primary | 51001–51004 | 8 | Candidate versus Classic, both seats |
| Replication | 51005–51020 | 32 | Same frozen candidate and settings, new seeds |
| Stock control | 52001–52004 | 8 per engine | Candidate and Classic versus the default AI, both seats |
| Fixed stock control | 52011–52014 | 8 per engine | Additional default AI panel with both leaders fixed to Revenant and fog checked at prestart |
| Campaigns | 53001–53005 | 5 per scenario per engine | Dead Water on NIGHTMARE and Heir to the Throne on HARD, opening scenarios |

The head-to-head arena uses Hamlets with 60 turns, fog for both players, 100 starting gold, identical Undead rosters and Revenant leaders. The host checks both openings and rejects a visible opponent at spawn. The stock control uses the ordinary CLI with the default Undead faction on each side and lets the game pick leaders. The ordinary CLI can select different leaders for the same seed. We added the fixed stock panel after observing this on development games, before any held-out matches. The fixed panel applies the Solver configuration only to the controlled seat and verifies both leaders and vision flags at prestart. Campaign benchmarks load the installed opening scenarios into the local test harness and check scripted victory events. They do not measure completion of an entire campaign or exercise desktop clicks.

### Matched baselines

Before running any of the reserved seeds we added two diagnostic controls. Replay all 40 direct matchups against Classic with the previous Neural Hamlets v2 provider and with the supervised starting checkpoint of the selected network. Use the same seed and seat pairs as the candidate and report each control separately. Keep the v2 executable and weights from the [original evaluation](NEURAL-HAMLETS.md). For the supervised control retain the same opening guard and campaign settings as the final model and omit all updates from game trajectories. If the candidate includes duel adjustments, their effects are part of the difference from the supervised control.

These additional 80 games are outside the 92-game evaluation. Their outcomes cannot change the selected model. Seeds and seats pair the trials, although different decisions can consume randomness differently. The v2 comparison includes changes to inputs, training data, architecture and strategy.

### Additional precision

The available time also permits a separate 60-game extension on 51021–51050. Use the same frozen candidate, both seats and the same settings against Classic. This extends the candidate estimate to 100 games. Keep the first eight, the next 32 and the additional 60 visible separately. Restrict direct comparisons with the two control models to the first 40 matched games. The extension is fixed before seeing any of the reserved results.

## Data separation

- Classic demonstrations were recorded in headless games. The older corpus contains 72 games against the default AI and 12 mirror games. The new mirror corpus uses 21101–21172 with Revenant, Dark Sorcerer and Bone Shooter leaders. Campaign examples use 21201–21210 and 21221–21230.
- Validation holds out whole games from 11325–11326, 11365–11372, 13111–13112, 21170–21172, 21210 and 21230 whenever the corresponding corpus is included. Both players of a game stay in the same split. Validation includes every candidate, even distant moves.
- Development games use separate seeds below 51000. Decisions on model width, checkpoint, preference weights and training settings may use these results. They do not count toward the final estimate.
- Both policies receive their own side-visible observations throughout. Opposing army values in a self-play trace are used only for training rewards after the match. The deployment build excludes sampling and trace collection.

## Training record

The previous Hamlets scorer had 72 inputs and one hidden layer of width 40. The new scorer uses 160 inputs and up to five hidden layers. Its output is a single logit. We trained the four starting networks below with PyTorch 2.9.1 in FP32 on an RTX 2050. The training cap is 144 options per duel decision and 160 per campaign decision. Mandatory options can exceed it. Validation always retains all alternatives.

| Network | Hidden widths | Parameters | Training games | Decisions | Validation decisions | Selected epoch | Exact action agreement |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Alpha | 128 / 96 / 48 | 37,697 | 99 | 22,258 | 1,677 | 10 | 57.96% |
| Beta | 192 / 128 / 64 / 32 | 65,985 | 141 | 39,032 | 2,769 | 15 | 60.09% |
| Gamma | 224 / 160 / 96 / 48 / 24 | 93,377 | 159 | 41,820 | 3,027 | 14 | 57.28% |
| Delta | 128 / 96 / 48 | 37,697 | 141 | 39,032 | 2,769 | 13 | 57.82% |

These agreement rates measure imitation on entire withheld games. Alpha trained through seed 21127. Beta and Delta used the full duel corpus. Delta reweighted 79 mirror demonstrations with discounted outcome credit of 1.35. Gamma also saw 18 campaign games in training. Only Beta and Delta share exactly the same training and validation games. Network width, data, random initialization and training hyperparameters all vary in these experiments.

| Network | Seed | Epoch limit | Batch | Learning rate | Dropout | Loss weights for end / move / attack / hire |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Alpha | 733 | 28 | 96 | 0.002 | 0.015 | 1 / 1 / 1 / 1 |
| Beta | 921 | 34 | 96 | 0.00155 | 0.025 | 1 / 1 / 1.25 / 1.06 |
| Gamma | 3481 | 32 | 112 | 0.00125 | 0.035 | 1.05 / 1 / 1.35 / 1.15 |
| Delta | 117 | 32 | 96 | 0.00185 | 0.018 | 1 / 1 / 1.05 / 1 |

### Reinforcement learning

The 37 PPO updates used 1,008 completed games with 166,200 sampled decisions. All games rotated seats. In alternating runs, odd rounds sampled both sides in self-play. Even rounds sampled only the learner against the fixed opponent. C used Classic in every round. All runs used up to 16 actions per sampled position, a batch size of 512 and a clipping range of 0.16. The largest absolute difference between recorded C++ scores and training scores before an update was 0.0000153.

| Run | Learner | Opponent | First seed | Rounds × games | Turn cap | Samples | Rate / temperature | Learning rate | Epochs / KL limit / anchor weight |
| --- | --- | --- | ---: | ---: | ---: | ---: | --- | ---: | --- |
| Warm-up | Alpha | Self | 23101 | 1 × 48 | 34 | 8,625 | 0.60 / 0.78 | 0.000023 | 5 / 0.012 / 0.05 |
| A | Warm-up | Alternate with Alpha | 23201 | 4 × 24 | 34 | 13,793 | 0.60 / 0.78 | 0.000024 | 5 / 0.012 / 0.05 |
| B | Beta | Alternate with Beta | 24001 | 10 × 32 | 38 | 62,464 | 0.72 / 0.78 | 0.000055 | 6 / 0.016 / 0.045 |
| C | A04 | Classic | 25001 | 6 × 16 | 40 | 9,819 | 0.62 / 0.83 | 0.000078 | 7 / 0.012 / 0.08 |
| D | B10 | Alternate with Delta | 26001 | 8 × 32 | 36 | 39,081 | 0.55 / 0.66 | 0.000064 | 6 / 0.012 / 0.08 |
| E | Delta | Alternate with B10 | 27001 | 8 × 24 | 36 | 32,418 | 0.65 / 0.75 | 0.000045 | 6 / 0.010 / 0.09 |

Each suffix denotes the number of completed updates in that run. All 1,008 games contributed to the experiment. The selected model uses only the stages in its own lineage. We also tested two offline advantage-weighted regression passes starting from B10. The first reused 94,701 samples from the warm-up and runs A–C for four epochs with temperature 0.75, learning rate 0.000023 and KL penalty 1.25. The second used all 166,200 samples for five epochs with temperature 0.67, learning rate 0.000027 and penalty 0.85. Neither pass collected additional games.

Hand tuning covered village capture, marching, attack combinations, recruitment mix, leader safety and campaign priorities. Some variants used fixed gains, while others fitted the 16 preferences in [undead.json](../scripts/neural/arena/undead.json) using the logged advantages with a local KL budget of 0.003. These variants stayed outside the Classic engine.
### Development selection

We evaluated six candidates on the same three sets of 12, 20 and 40 games against Classic. The two shortlisted policies use [six manual preferences](../scripts/neural/arena/lanes.json) for villages, reserves and ghosts. One starts at B10 and the other starts at B10 followed by the five-epoch offline update. Both use twelve extra channels per hidden layer. We extended their development series with another 24 games apiece at 33001–33012 before selecting the checkpoint.

Selection uses total game points against Classic across the four sets, one point per win and half a point per draw. If the two totals are within one point, prefer the higher combined result against the fixed default AI at 32001–32006 and on the two campaign openings at 22401–22405. Choose campaign weights by total wins over those ten opening trials, then prefer the standard settings on a tie. The settings were tested on development games and cannot change the duel scores. The development series guided model choice and is separate from the final estimate.

## Development results

The [480 development games](neural-arena-development.csv) in the comparison below use the same fog, gold, rosters, leaders, clock and 60-turn cap as the direct evaluation. The entries are wins / losses / draws against Classic. The first three panels were shared by all six policies. Only the two finalists were run on the fourth. The table excludes earlier screening experiments and all games used to update weights.

| Candidate | 22701–22706 | 30001–30010 | 31001–31020 | First 72 | 33001–33012 | Final 96 |
| --- | --- | --- | --- | --- | --- | --- |
| E08 | 5 / 7 / 0 | 11 / 9 / 0 | 12 / 28 / 0 | 28 / 44 / 0 | — | — |
| B10 plus four offline epochs | 5 / 7 / 0 | 10 / 10 / 0 | 11 / 29 / 0 | 26 / 46 / 0 | — | — |
| B10 | 7 / 5 / 0 | 9 / 11 / 0 | 16 / 23 / 1 | 32 / 39 / 1 | — | — |
| B10 plus five offline epochs | 7 / 5 / 0 | 8 / 12 / 0 | 16 / 24 / 0 | 31 / 41 / 0 | — | — |
| B10 plus manual preferences | 7 / 5 / 0 | 7 / 12 / 1 | 23 / 17 / 0 | 37 / 34 / 1 | 10 / 14 / 0 | 47 / 48 / 1 |
| B10 plus five offline epochs and manual preferences | 7 / 5 / 0 | 12 / 8 / 0 | 16 / 22 / 2 | 35 / 35 / 2 | 7 / 17 / 0 | 42 / 52 / 2 |

The six preferences improved the B10 score from 32.5 to 37.5 points on the first 72 games. All the net gain came from the third panel. The difference is too variable across panels to assign a precise causal effect. On the full 96 games the two finalists scored 47.5 and 43 points. The higher score selected **B10 plus manual preferences** without a tie break. The two finalists respectively won 10 and 11 of their 12 development games against the fixed default AI.

The campaign table gives wins out of five on seeds 22401–22405 for each opening. The three numbers in each row set the mission, pressure and screen preferences in that order. The extra offline pass below is the five-epoch run.

| Settings | B10 with preferences, DW | B10 with preferences, HttT | With offline pass, DW | With offline pass, HttT |
| --- | ---: | ---: | ---: | ---: |
| 1 / 1 / 1 | 0 | 4 | 0 | 1 |
| 0.55 / 3.6 / 1.1 | 0 | 3 | 0 | 3 |
| 0.85 / 2.3 / 1.8 | 0 | 5 | 1 | 5 |
| 0.3 / 5 / 1.35 | 1 | 5 | 0 | 4 |

Experiments that kept the king near his keep and others that emphasized low-cost recruits failed to win any of their three-seed Dead Water trials. We discarded the keep rule. The selected campaign settings push units toward the objective and penalize exposing critical characters. The campaign code uses hand-written scoring with a bounded neural contribution. A single successful invasion in development gives little evidence of reliability.

## Frozen artifacts

We froze the weights at commit `516addf32f161ecb41032162a8297e406e94d6c5` on December 16, 2026 at 04:10:30 UTC+8. A [local practice build](../docs/NEURAL-ARENA.md#run-locally) loads the [checkpoint](../neural/models/arena.wsnn) without an inference framework. The initial Beta network has 65,985 trainable parameters. Its ten PPO rounds used 320 games and 62,464 sampled decisions. Adding [the six preferences](../scripts/neural/arena/lanes.json) changed the hidden widths to 204 / 140 / 76 / 44. The exported dense storage contains 75,693 scalars, including zero connections and fixed parameters. The model is 1,397,006 bytes. The deployed C++ executable is 450,048 bytes.

| Artifact | SHA-256 |
| --- | --- |
| Selected checkpoint | `19b3df4c71cca525ecef75305dafa5897d9786daf3fd912adcc79a3175060d6c` |
| Supervised checkpoint with the same opening and campaign settings | `71823bf11807e2081949a3796b17627be18ad12d389dbf298484b4114e692a66` |
| Tested v3 executable | `221a99fea67c9b97e24356e437c1cb21c9d87a5cee302585b9aadc0e1bdec65b` |
| Tested v2 executable | `ddb4ed80451177e1c1fce0ebefbeb227c3aaf111991e7f6c04921a0388047bbf` |
| Tested v2 checkpoint | `c882e024eec3add0edb50e33861a79ca6dcad95f35a13671398aa8eee74eae06` |
| CLI host | `88008384ce4eb095365a4beb313421943eaa856881a3c73757bd79e2245e0461` |
| Desktop host | `5c5d436c56b762aec616cb60db0708b1dddfff90cfd69566d615629db6d07d96` |

To reproduce the export from a B10 checkpoint in the [training workflow](../docs/NEURAL-ARENA.md), run the commands below in a fresh output directory. Keep an untuned copy for comparison.

```powershell
python "$tools/adapt.py" "$pool/b-10.wsnn" "$tools/lanes.json" "$pool/lanes.wsnn"
python "$tools/calibrate.py" "$pool/lanes.wsnn" "$pool/arena.wsnn" opening=1 mission=.3 pressure=5 screen=1.35
```

## Default AI controls

All games used Hamlets, both seats, the Undead roster, fog and a 60-turn limit. Counts are wins / losses / draws. [Per-game records](neural-arena-games.csv) include both panels and each controlled leader.

| Conditions | Neural Arena | Classic |
| --- | ---: | ---: |
| Both leaders fixed to Revenant | 8 / 0 / 0 | 7 / 1 / 0 |
| Default CLI leader selection | 7 / 1 / 0 | 6 / 2 / 0 |

The fixed comparison gives each engine the same opening conditions. In the ordinary CLI games the neural side drew three Revenants and one Dark Sorcerer, while Classic drew one Revenant and three Dark Sorcerers. Both had two Bone Shooters and two Deathblades. The one-game margins do not establish superiority over Classic.

## Highest-difficulty opening scenarios

Each entry gives the event and final player turn. An escape required both Konrad and Delfador to survive. An invasion win required both the death of Mal-Kevek and the game's side-one victory. The harness ran the installed opening with local scenario transitions disabled. The results cover these two scenarios only.

| Seed | Dead Water, Neural Arena | Dead Water, Classic | Heir to the Throne, Neural Arena | Heir to the Throne, Classic |
| ---: | --- | --- | --- | --- |
| 53001 | Kai Krellis died, 17 | Cylanna died, 16 | Escaped, 10 | Escaped, 12 |
| 53002 | Cylanna died, 16 | Kai Krellis died, 16 | Escaped, 10 | Escaped, 11 |
| 53003 | Cylanna died, 17 | Kai Krellis died, 14 | Escaped, 10 | Escaped, 12 |
| 53004 | Cylanna died, 12 | Kai Krellis died, 16 | Escaped, 11 | Escaped, 9 |
| 53005 | Cylanna died, 18 | Kai Krellis died, 14 | Konrad died, 10 | Escaped, 12 |
| **Wins** | **0/5** | **0/5** | **4/5** | **5/5** |

Neural Arena recruited 11–16 units in each invasion and six in every escape scenario. The invasion remains a major weakness. The two policies lost different characters in most games, and the development gain from pushing toward the enemy leader failed to repeat. The full [campaign records](neural-arena-games.csv) include recruits and action counts.
