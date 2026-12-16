# Neural Hamlets evaluation

December 15–16, 2026 · Wesnoth 1.18.8 · Windows x64 · CPU inference

The assisted provider won 1 of 8 direct games against Classic. It fell short of the target of roughly equal strength. On the shared stock opponent panel it won 7 of 8 and Classic won 8 of 8. The campaign results below cover **only the opening scenario** of each campaign. [Build and repeat the experiments](../docs/NEURAL.md#neural-hamlets).

## Campaign results

The final test used five new seeds for each opening after the code and weights were fixed. Both games used the highest difficulty defined by the installed campaign. Dead Water uses `NIGHTMARE` in `01_Invasion` with 26 turns. Heir to the Throne uses `HARD` in `01_The_Elves_Besieged` with 12 turns. The columns show the last player turn, followed by the total number of recruits.

| Seed | Dead Water outcome | Turn | Recruits | Heir to the Throne outcome | Turn | Recruits |
| ---: | --- | ---: | ---: | --- | ---: | ---: |
| 19201 | Kai Krellis died | 26 | 14 | Konrad escaped | 10 | 6 |
| 19202 | Kai Krellis died | 10 | 13 | Konrad escaped | 12 | 6 |
| 19203 | Kai Krellis died | 12 | 10 | Konrad escaped | 12 | 6 |
| 19204 | Kai Krellis died | 11 | 12 | Konrad died | 6 | 6 |
| 19205 | Kai Krellis died | 6 | 11 | Konrad escaped | 11 | 6 |
| **Wins** | **0/5** | | | **4/5** | | |

These ten trials recorded 1,207 decisions, no skipped actions, no timeouts, no fallback to Classic and no handoffs. The highest measured times were 165 ms at game start, 87 ms at turn start and 89 ms for an ordinary decision.

### Development panel and variation

The earlier seeds were used to inspect failures and tune the provider. Treat them separately. On these seeds, the neural scorer alone lost all ten games. Cylanna died in all five Dead Water trials. Delfador died three times and Konrad twice in Heir to the Throne. An intermediate assisted build won 3/5 escapes on this panel. The final executable produced the following results.

| Seed | Dead Water | Heir to the Throne |
| ---: | --- | --- |
| 19101 | Kai Krellis died, turn 11 | Konrad died, turn 5 |
| 19102 | Kai Krellis died, turn 13 | Escaped, turn 10 |
| 19103 | Mal-Kevek defeated, turn 22 | Konrad died, turn 5 |
| 19104 | Kai Krellis died, turn 12 | Konrad died, turn 7 |
| 19105 | Cylanna died, turn 13 | Konrad died, turn 6 |

Across the two panels the same final executable won 1/10 invasions and 5/10 escapes. The large difference between the two sets of five is a reason to avoid extrapolating an 80% escape rate. The provider reserves the signpost for the leader and scores the route to it. It can still expose critical characters and has no campaign-specific training data.

The [campaign harness](../scripts/benchmarks/bench-campaign.ps1) adapts a local copy of each scenario to a headless AI match. It checks the original opening, difficulty, sides and events. It disables scenario transitions. An escape requires the scripted exit with Konrad and Delfador alive and the matching game-end turn. An invasion victory requires both Mal-Kevek's death and the engine's side 1 win. The local defeat event alone is ambiguous in headless mode. All trials used a strict external session with normal combat rolls.

## Direct Hamlets games

Both sides had the same default Undead recruit list, a Revenant, 100 gold, fog and no shroud. A private era fixed the leader. The [arena](../tests/NeuralArena.cs) rejected unexpected openings. Neither side saw its opponent at spawn. Two independent sessions played each seed with seats swapped, with a 60-turn cap. Recruitment choices were free. The table gives results from the assisted provider's perspective.

| Seed | Played first | Played second |
| ---: | --- | --- |
| 17201 | Loss, turn 24 | Loss, turn 22 |
| 17202 | Loss, turn 13 | Loss, turn 21 |
| 17203 | Win, turn 27 | Loss, turn 13 |
| 17204 | Loss, turn 13 | Loss, turn 18 |

The arena verified 1,054 provider replies. One winning order ended the game before Wesnoth returned a completion callback. We checked the final reply separately. The other 1,053 callbacks included 907 regular steps with a median of 28 ms, a 95th percentile of 41 ms and a maximum of 47 ms. The maximum first step of a turn was 58 ms and the maximum opening was 175 ms. No step exceeded its 1,000, 5,000 or 10,000 ms limit. No action was skipped and no engine fallback was permitted.

Earlier experiments underline the risk of selecting a model on a small panel. The selected raw network scored 4/8 on development seeds 12002–12005 and 0/8 on unseen seeds 17011–17014. An intermediate assisted version scored 2/8 replaying 17011–17014 and 1/8 on 17101–17104. The final 17201–17204 panel used distinct seeds. None of these matches contributed training labels.

## Common opponent

Both providers and Classic faced the stock AI with the same map, faction, seat and seed settings. The stock control used default leader selection. Only direct mirror games locked the leader. W and L refer to the tested engine, with the turn number after the result.

| Seed | Classic first / second | Neural only first / second | Assisted first / second |
| ---: | --- | --- | --- |
| 18011 | W17 / W47 | L17 / W27 | W18 / W18 |
| 18012 | W14 / W21 | W23 / W17 | W18 / W15 |
| 18013 | W17 / W16 | W28 / W29 | W27 / W19 |
| 18014 | W17 / W17 | W22 / W24 | W16 / L20 |
| **Wins** | **8/8** | **7/8** | **7/8** |

The stock controls used `WesDuel.exe play --map hamlets --faction Undead --enemy Undead --opponent default --vision fog --turns 60 --strict-engine` with the appropriate `--seed`, `--side` and `--engine`. Both provider runs used `--engine neural-hamlets --model hamlets.wsnn`. None of the 24 games had a timeout, skip or fallback. Stock performance did not predict parity against Classic.

## Model and checks

The selected network learned from 7,571 positions in 44 games. The trainer used 1,276,160 candidate rows after sampling, seed 3418 and ten epochs. Mean training cross-entropy decreased from 5.155916 to 1.405418. Held-out actions matched Classic exactly in 53.15% of 286 stock-opponent positions and 52.08% of 505 self-play positions. Other experimental fits included six factions, longer training and averaging policies. The retained weights came from the Undead subset and mirror games only.

The 36,367-byte [model file](../neural/models/hamlets.wsnn) reproduced byte-for-byte on the original records. Regenerating games may change decisions even at the same seed. Timing, engine state and ties can vary. Test results measure these runs only.

| Artifact | SHA-256 |
| --- | --- |
| Learned weights | `C882E024EEC3ADD0EDB50E33861A79CA6DCAD95F35A13671398AA8EEE74EAE06` |
| Tested assisted C++ executable | `DDB4ED80451177E1C1FCE0EBEFBEB227C3AAF111991E7F6C04921A0388047BBF` |
| Shipped CLI host | `88008384CE4EB095365A4BEB313421943EAA856881A3C73757BD79E2245E0461` |

The legacy feature tests, tactical input tests, seeded training test, signpost reservation test, stock adapter, strict CLI match, desktop selection and practice launch passed. The existing release checks passed with unchanged executable and manifest hashes. The model and provider are development artifacts and are excluded from the Windows release ZIP.


## Manual calibration experiment

We kept the published weights fixed and tested a separate candidate. For each selected input column and hidden unit we added `adjustment * output[h] / sum(output²)` to its incoming weight. Adjustments were −16 for risk, +7 for kill, −8 for death, −3 for end-turn, +2.5 for cover and +4 for capturing enemy villages. The tanh layer changes the effective shift across positions. This changed 240 weights and left the architecture intact.

Using the same executable and repeating the test seeds, the candidate scored 1/5 on Dead Water (19202), 4/5 on Heir to the Throne (all except 19203) and 0/8 against Classic. There were no timeouts, skipped actions or handoffs. It did not improve direct play and the small campaign sample is inconclusive. The original trained weights remain the default.
