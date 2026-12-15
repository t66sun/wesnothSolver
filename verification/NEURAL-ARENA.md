# Neural Arena evaluation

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
